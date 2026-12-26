using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Text.Json;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Keys;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Memory;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.LayoutEngine;
using FFXIVClientStructs.FFXIV.Client.LayoutEngine.Layer;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Component.GUI;
using FFXIVClientStructs.Interop;
using FFXIVClientStructs.STD;
using Lumina.Excel;
using Lumina.Excel.Sheets;
using GameObjectStruct = FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject;
using static GrabbySlappy.RoomFollowCore;

namespace GrabbySlappy;

// Follow a pair through housing doors, walk-through zone lines, free Warp doors/NPCs, ward entries/exits,
// and free Aethernet shards (opt-in: Settings.FollowThroughDoors, off by default).
// Pure protocol, validation, and room math live in RoomFollowCore.cs.
// Destination-driven: the leader broadcasts the verified destination and origin anchor after zoning—never raw
// SelectString indices (owner menus differ from guest menus). The follower walks to the same anchor via
// WalkWithPair's normal movement input, verifies the anchor against local game data (0 gil only), handles
// whichever localized dialog appears (YesAlready-safe), and resumes hand-hold, leash, carry, or tail drag.
public sealed partial class Plugin {
    // ------------------------------------------------------------------ Accept-Once consent helpers

    // Refresh consent expiry timestamps when a rejoin completes so the 2 s grace window does not expire
    // the moment RoomFollowKeepsConsent(uid) turns false.
    private void TouchOnceConsent(string uid, DateTime now) {
        if(handsOnce.Contains(uid)) handsJoinedAt[uid] = now;
        if(leashOnce.Contains(uid)) leashOnAt[uid] = now;
        if(balloonOnce.Contains(uid)) balloonOnAt[uid] = now;
        if(carryOnce.Contains(uid)) OnceOn('c', uid, true);
        if(tailDragOnce.Contains(uid)) OnceOn('t', uid, true);
    }

    private void ClearOnceConsent(string uid) {
        handsOnce.Remove(uid);
        leashOnce.Remove(uid);
        balloonOnce.Remove(uid);
        carryOnce.Remove(uid);
        tailDragOnce.Remove(uid);
    }

    // ------------------------------------------------------------------ localized Lumina text & O(1) anchor lookups

    private sealed class TravelTexts {
        public string EnterYourRoomYesno = string.Empty;
        public string[] EnterFcRoomLiterals = Array.Empty<string>();
        public string[] EnterApartmentLiterals = Array.Empty<string>();
        public string[] TravelToWardLiterals = Array.Empty<string>();
        public readonly Dictionary<TravelDestKind, HashSet<string>> Select = new();
        public readonly Dictionary<TravelDestKind, HashSet<string>> Yesno = new();

        public void AddSelect(TravelDestKind kind, string text) {
            if(text.Length == 0) return;
            if(!Select.TryGetValue(kind, out var set)) Select[kind] = set = new(StringComparer.Ordinal);
            set.Add(text);
        }

        public void AddYesno(TravelDestKind kind, string text) {
            if(text.Length == 0) return;
            if(!Yesno.TryGetValue(kind, out var set)) Yesno[kind] = set = new(StringComparer.Ordinal);
            set.Add(text);
        }
    }

    private readonly record struct FreeWarpEntry(uint WarpRowId, uint DestTerritory, string Question, string Name);

    // Never include "Go to your apartment" / "Move to your private chambers" / "Travel to ward with private estate"
    // shortcuts so both guests and owners work identically across all client languages.
    private static readonly (TravelDestKind Kind, string Sheet, uint Row)[] SelectRawRows = {
        (TravelDestKind.PrivateRoom, "custom/003/HouFixMansionEntrance_00359", 2),
        (TravelDestKind.PrivateRoom, "custom/003/HouFixMansionEntrance_00359", 5),
        (TravelDestKind.PrivateRoom, "custom/003/HouFixMansionExit_00362", 6),
        (TravelDestKind.PrivateRoom, "custom/001/CmnDefHousingPersonalRoomEntrance_00178", 2),
        (TravelDestKind.PrivateRoom, "custom/001/CmnDefHousingPersonalRoomExit_00179", 2),
        (TravelDestKind.Workshop, "custom/001/CmnDefHousingPersonalRoomEntrance_00178", 11),
        (TravelDestKind.ApartmentLobby, "custom/003/HouFixMansionEntrance_00359", 1),
        (TravelDestKind.ApartmentLobby, "custom/003/HouFixMansionExit_00362", 4),
        (TravelDestKind.EstateInterior, "custom/001/CmnDefHousingPersonalRoomExit_00179", 3),
        (TravelDestKind.Exterior, "custom/003/HouFixMansionExit_00362", 3),
        (TravelDestKind.CityAethernet, "transport/Aetheryte", 1),
        (TravelDestKind.Ward, "transport/Aetheryte", 2),
    };

    private static readonly (TravelDestKind Kind, uint WarpRow)[] YesnoWarpRows = {
        (TravelDestKind.EstateInterior, 131148),
        (TravelDestKind.Exterior, 131149),
        (TravelDestKind.Ward, 131158),
        (TravelDestKind.Ward, 131160),
    };

    private static readonly (TravelDestKind Kind, string Sheet, uint Row)[] YesnoRawRows = {
        (TravelDestKind.EstateInterior, "custom/002/CmnDefHousingWorkshopExit_00225", 0),
        (TravelDestKind.Exterior, "custom/003/HouFixMansionExit_00362", 0),
    };

    private static readonly (string Name, int CancelArg)[] TravelAddons = {
        ("SelectYesno", 1),
        ("SelectString", -1),
        ("MansionSelectRoom", -1),
        ("HousingSelectBlock", -2),
        ("TelepotTown", -1),
    };

    private TravelTexts? travelTexts;

    private static string NormalizeDialogText(string s) => s.Replace('\u00A0', ' ').Trim();

    private TravelTexts GetTravelTexts() {
        if(travelTexts != null) return travelTexts;
        var t = new TravelTexts();
        try {
            string RawText(string sheetName, uint rowId) {
                var row = Data.GetExcelSheet<RawRow>(name: sheetName)?.GetRowOrDefault(rowId);
                return row == null ? string.Empty : NormalizeDialogText(row.Value.ReadStringColumn(1).ExtractText());
            }
            var warp = Data.GetExcelSheet<Warp>();
            if(warp != null) {
                foreach(var (kind, rowId) in YesnoWarpRows)
                    t.AddYesno(kind, NormalizeDialogText(warp.GetRowOrDefault(rowId)?.Question.ExtractText() ?? string.Empty));
            }
            var addon = Data.GetExcelSheet<Addon>();
            if(addon != null) {
                string AddonText(uint rowId) => NormalizeDialogText(addon.GetRowOrDefault(rowId)?.Text.ExtractText() ?? string.Empty);
                string[] AddonTemplate(uint rowId) =>
                    addon.GetRowOrDefault(rowId) is { } r ? ExtractTemplateLiterals(r.Text.ToMacroString()) : Array.Empty<string>();
                t.EnterYourRoomYesno = AddonText(6782);
                t.EnterFcRoomLiterals = AddonTemplate(6461);
                t.EnterApartmentLiterals = AddonTemplate(6784);
                t.TravelToWardLiterals = AddonTemplate(6355);
                var travelSel = AddonText(17015);
                t.AddYesno(TravelDestKind.HousingAethernet, travelSel);
                t.AddYesno(TravelDestKind.CityAethernet, travelSel);
                t.AddSelect(TravelDestKind.Ward, AddonText(6349));
                t.AddSelect(TravelDestKind.WardExit, AddonText(6403));
            }
            foreach(var (kind, sheet, row) in SelectRawRows) t.AddSelect(kind, RawText(sheet, row));
            foreach(var (kind, sheet, row) in YesnoRawRows) t.AddYesno(kind, RawText(sheet, row));
        } catch(Exception ex) {
            Log.Error(ex, "[room follow] failed to load localized housing text sheets");
        }
        return travelTexts = t;
    }

    private static bool TryReadFreeWarp(ExcelSheet<Warp> warpSheet, uint warpRowId, out FreeWarpEntry entry) {
        entry = default;
        if(!IsWarpRowId(warpRowId) || warpSheet.GetRowOrDefault(warpRowId) is not { } w) return false;
        var destTerr = w.TerritoryType.RowId;
        if(destTerr == 0) return false;
        // Strict 0-gil guard: never follow paid ferries or gil-gated warps.
        if(w.WarpCondition.RowId != 0 && (w.WarpCondition.ValueNullable?.Gil ?? 0) > 0) return false;
        var wl = w.WarpLogic.RowId != 0 ? w.WarpLogic.ValueNullable : null;
        var question = NormalizeDialogText(w.Question.ExtractText());
        if(question.Length == 0 && wl != null) question = NormalizeDialogText(wl.Value.Question.ExtractText());
        var name = NormalizeDialogText(w.Name.ExtractText());
        if(name.Length == 0 && wl != null) name = NormalizeDialogText(wl.Value.WarpName.ExtractText());
        entry = new FreeWarpEntry(warpRowId, destTerr, question, name);
        return true;
    }

    // O(1) Lumina lookups by object BaseId (no upfront full-sheet EObj/ENpcBase scans).
    private bool TryGetHousingAethernetId(uint eobjId, out uint haId) {
        haId = 0;
        var dataId = Data.GetExcelSheet<EObj>()?.GetRowOrDefault(eobjId)?.Data.RowId ?? 0;
        if(dataId == 0 || (Data.GetExcelSheet<HousingAethernet>()?.GetRowOrDefault(dataId)?.TerritoryType.RowId ?? 0) == 0) return false;
        haId = dataId;
        return true;
    }

    private bool TryGetCityAetheryteGroup(uint aeId, out byte group) {
        group = Data.GetExcelSheet<Aetheryte>()?.GetRowOrDefault(aeId)?.AethernetGroup ?? 0;
        return group != 0;
    }

    private bool TryGetFreeWarpEObj(uint eobjId, out FreeWarpEntry entry) {
        entry = default;
        if(IsWhitelistedDoor(eobjId)) return false;
        var warp = Data.GetExcelSheet<Warp>();
        var dataId = Data.GetExcelSheet<EObj>()?.GetRowOrDefault(eobjId)?.Data.RowId ?? 0;
        return warp != null && TryReadFreeWarp(warp, dataId, out entry);
    }

    private bool HasFreeWarpNpc(uint npcId, uint destTerritory = 0, Func<FreeWarpEntry, bool>? pred = null) {
        var warp = Data.GetExcelSheet<Warp>();
        var npc = Data.GetExcelSheet<ENpcBase>()?.GetRowOrDefault(npcId);
        if(warp == null || npc == null) return false;
        foreach(var dataRef in npc.Value.ENpcData) {
            if(!TryReadFreeWarp(warp, dataRef.RowId, out var e)) continue;
            if(destTerritory != 0 && e.DestTerritory != destTerritory) continue;
            if(pred == null || pred(e)) return true;
        }
        return false;
    }

    private bool MatchesFreeWarpText(TravelHint hint, string text, bool question) {
        if(text.Length == 0) return false;
        bool Hit(FreeWarpEntry e) {
            var expected = question ? e.Question : e.Name;
            return e.DestTerritory == hint.To.Territory && expected.Length > 0 && string.Equals(text, expected, StringComparison.Ordinal);
        }
        if(hint.AnchorKind == AnchorKind.WarpObject)
            return TryGetFreeWarpEObj(hint.AnchorId, out var obj) && Hit(obj);
        if(hint.AnchorKind == AnchorKind.WarpNpc || (question && hint.AnchorKind == AnchorKind.WardEntranceNpc))
            return HasFreeWarpNpc(hint.AnchorId, hint.To.Territory, Hit);
        return false;
    }

    private static unsafe StdMap<ulong, Pointer<ILayoutInstance>>* ActiveExitRangeMap() {
        var world = LayoutWorld.Instance();
        if(world == null || world->ActiveLayout == null) return null;
        var key = InstanceType.ExitRange;
        return world->ActiveLayout->InstancesByType.TryGetValuePointer(in key, out var mapPtr) && mapPtr != null ? mapPtr->Value : null;
    }

    private unsafe bool TryFindActiveExitRange(uint instanceKey, uint destTerritory, Vector3 nearPos, out Vector3 center) {
        center = default;
        var map = ActiveExitRangeMap();
        if(map == null) return false;
        foreach(var kv in *map) {
            var inst = (ExitRangeLayoutInstance*)kv.Item2.Value;
            if(inst == null || inst->Id.InstanceKey != instanceKey || inst->TerritoryType != destTerritory) continue;
            var pos = inst->Transform.Translation;
            var scale = inst->Transform.Scale;
            if(Vector3.Distance(pos, nearPos) > MathF.Max(22f, MathF.Max(MathF.Abs(scale.X), MathF.Abs(scale.Z)) + 14f)) continue;
            center = pos;
            return true;
        }
        return false;
    }

    private bool IsWhitelistedAnchor(TravelHint hint) => hint.AnchorKind switch {
        AnchorKind.Door => IsWhitelistedDoor(hint.AnchorId),
        AnchorKind.HousingAethernet => TryGetHousingAethernetId(hint.AnchorId, out _),
        AnchorKind.CityAetheryte => TryGetCityAetheryteGroup(hint.AnchorId, out _),
        AnchorKind.WardEntranceNpc => IsWhitelistedWardNpc(hint.AnchorId),
        AnchorKind.WardPortalGate => hint.AnchorId == PortalGateAnchorId,
        AnchorKind.ExitRange => TryFindActiveExitRange(hint.AnchorId, hint.To.Territory, hint.AnchorPos, out _),
        AnchorKind.WarpObject => TryGetFreeWarpEObj(hint.AnchorId, out var w) && w.DestTerritory == hint.To.Territory,
        AnchorKind.WarpNpc => HasFreeWarpNpc(hint.AnchorId, hint.To.Territory),
        _ => false,
    };

    private static ObjectKind ExpectedObjectKind(AnchorKind kind) => kind switch {
        AnchorKind.CityAetheryte => ObjectKind.Aetheryte,
        AnchorKind.WardEntranceNpc or AnchorKind.WarpNpc => ObjectKind.EventNpc,
        _ => ObjectKind.EventObj,
    };

    // ------------------------------------------------------------------ location & proximity helpers

    private static unsafe TravelPlace CurrentTravelPlace() {
        var territory = Client.TerritoryType;
        var hm = HousingManager.Instance();
        if(hm == null) return new TravelPlace(territory, 0, -1, 0, TravelDestKind.Unknown, false);
        var isInside = hm->IsInside();
        var isOutside = hm->IsOutside();
        var room = Math.Max(0, (int)hm->GetCurrentRoom());
        return new TravelPlace(territory, hm->GetCurrentHouseId().Id, (int)hm->GetCurrentWard(), room,
            ClassifyDestination(territory, isInside, isOutside, hm->IsInWorkshop(), room), isOutside);
    }

    private bool AtTravelDestination(TravelPlace cur, TravelHint hint, bool sawBetweenAreas) {
        if(!MatchesPlaceDestination(cur, hint.To)) return false;
        if(hint.To.Kind == TravelDestKind.Ward && hint.ToTargetId != 0) {
            if(Objects.LocalPlayer is not { } selfW) return false;
            return ResolveNearestHousingAethernet(cur.Territory, selfW.Position) == hint.ToTargetId;
        }
        if(hint.To.Kind == TravelDestKind.HousingAethernet) {
            if(Objects.LocalPlayer is not { } selfHa) return sawBetweenAreas;
            return FindNearestShard(selfHa.Position, 18f, housing: true) == hint.ToTargetId
                || (sawBetweenAreas && Vector3.Distance(selfHa.Position, hint.AnchorPos) > 10f);
        }
        if(hint.To.Kind == TravelDestKind.CityAethernet && hint.From.Territory == hint.To.Territory) {
            if(Objects.LocalPlayer is not { } selfAe) return sawBetweenAreas;
            return FindNearestShard(selfAe.Position, 20f, housing: false) == hint.ToTargetId
                || (sawBetweenAreas && Vector3.Distance(selfAe.Position, hint.AnchorPos) > 10f);
        }
        return true;
    }

    private (IGameObject? Obj, uint ShardId) FindNearestHousingAethernetObject(Vector3 pos, float maxDist) {
        var bestDist = maxDist;
        IGameObject? bestObj = null;
        uint bestId = 0;
        foreach(var obj in Objects) {
            if(obj.ObjectKind != ObjectKind.EventObj || !TryGetHousingAethernetId(obj.BaseId, out var haId)) continue;
            var dist = Vector3.Distance(pos, obj.Position);
            if(dist <= bestDist) { bestDist = dist; bestObj = obj; bestId = haId; }
        }
        return (bestObj, bestId);
    }

    private uint FindNearestShard(Vector3 pos, float maxDist, bool housing) {
        if(housing) return FindNearestHousingAethernetObject(pos, maxDist).ShardId;
        var bestDist = maxDist;
        uint bestId = 0;
        foreach(var obj in Objects) {
            if(obj.ObjectKind != ObjectKind.Aetheryte || !TryGetCityAetheryteGroup(obj.BaseId, out _)) continue;
            var dist = Vector3.Distance(pos, obj.Position);
            if(dist <= bestDist) { bestDist = dist; bestId = obj.BaseId; }
        }
        return bestId;
    }

    // Resolves the closest HousingAethernet shard to a world position, falling back to Lumina Level
    // coordinates during early fade-in before EventObj crystals finish spawning.
    private uint ResolveNearestHousingAethernet(uint territory, Vector3 pos) {
        var near = FindNearestShard(pos, 45f, housing: true);
        if(near != 0) return near;
        var haSheet = Data.GetExcelSheet<HousingAethernet>();
        var levelSheet = Data.GetExcelSheet<Level>();
        if(haSheet == null || levelSheet == null) return 0;
        uint bestRow = 0;
        var bestDistSq = float.MaxValue;
        foreach(var r in haSheet) {
            if(r.TerritoryType.RowId != territory || r.Level.RowId == 0) continue;
            if(levelSheet.GetRowOrDefault(r.Level.RowId) is not { } lv) continue;
            var distSq = Vector3.DistanceSquared(pos, new Vector3(lv.X, lv.Y, lv.Z));
            if(bestRow == 0 || distSq < bestDistSq) { bestDistSq = distSq; bestRow = r.RowId; }
        }
        return bestRow;
    }

    private uint ResolveCityAethernetDestination(byte originGroup, uint originAetheryteId, uint destTerritory, Vector3 destPos) {
        var near = FindNearestShard(destPos, 22f, housing: false);
        if(near != 0 && near != originAetheryteId && TryGetCityAetheryteGroup(near, out var nearGroup) && nearGroup == originGroup)
            return near;
        // Gate / airship landing with no crystal at the landing spot: match by AethernetGroup + Territory + Level position.
        var aeSheet = Data.GetExcelSheet<Aetheryte>();
        var levelSheet = Data.GetExcelSheet<Level>();
        if(aeSheet == null) return 0;
        uint bestRow = 0;
        var bestDistSq = float.MaxValue;
        foreach(var r in aeSheet) {
            if(r.AethernetGroup != originGroup || r.RowId == originAetheryteId || r.Territory.RowId != destTerritory) continue;
            var distSq = float.MaxValue - 1f;
            if(levelSheet != null && r.Level.Count > 0 && r.Level[0].RowId != 0 && levelSheet.GetRowOrDefault(r.Level[0].RowId) is { } lv)
                distSq = Vector3.DistanceSquared(destPos, new Vector3(lv.X, lv.Y, lv.Z));
            if(bestRow == 0 || distSq < bestDistSq) { bestDistSq = distSq; bestRow = r.RowId; }
        }
        return bestRow;
    }

    private bool DoorFollowUnsafeNow() =>
        NoFollowHere || Client.IsGPosing || SelfRiding()
        || Conditions[ConditionFlag.InCombat] || InCutscene
        || Conditions[ConditionFlag.Crafting] || Conditions[ConditionFlag.PreparingToCraft]
        || Conditions[ConditionFlag.ExecutingCraftingAction] || Conditions[ConditionFlag.Gathering]
        || Conditions[ConditionFlag.ExecutingGatheringAction];

    // ------------------------------------------------------------------ leader side (destination-driven, supports chaining)

    private readonly record struct TrackedAnchor(
        AnchorKind Kind, uint DataId, Vector3 Pos,
        uint HousingAethernetId = 0, byte AetheryteGroup = 0, uint DestTerritory = 0);

    private sealed class LeaderTravelSnapshot {
        public TravelPlace From;
        public Vector3 FromPos;
        public List<TrackedAnchor> Anchors = new();
        public DateTime SeenAt;
        public List<(string Uid, TravelLinkInfo Link)> Links = new();

        public TrackedAnchor? FindAnchor(AnchorKind kind, uint destTerritory = 0) {
            foreach(var a in Anchors)
                if(a.Kind == kind && (destTerritory == 0 || a.DestTerritory == 0 || a.DestTerritory == destTerritory)) return a;
            return null;
        }
    }

    private const float LeaderDoorTrackRange = 7.5f;
    private const float LeaderAetheryteTrackRange = 11.0f;
    private const float LeaderExitRangeTrackRange = 14.0f;
    private const double LeaderDoorGraceSeconds = 12.0;
    private const double LeaderPendingTimeoutSeconds = 35.0;
    private const double LeaderHintTtlSeconds = 25.0;
    private const double LeaderDestSettleSeconds = 4.0;

    private LeaderTravelSnapshot? lastNearAnchor;
    private LeaderTravelSnapshot? pendingLeaderTravel;
    private DateTime pendingLeaderLandedAt;
    private bool leaderWasBetweenAreas;
    private long lastAnchorScanMs;
    private int travelHintSeq;
    private TravelHint? activeLeaderHint;
    private DateTime activeLeaderHintExpires;
    private DateTime travelHoldHereUntil;
    private bool travelHoldHereActive;

    /// <summary>Keep the WebSocket open across area loads while a lead/follow transition or rejoin is active.</summary>
    private bool RoomFollowNeedsSyncDuringLoad() =>
        lastNearAnchor != null || pendingLeaderTravel != null || activeLeaderHint != null
        || roomFollow != null || doorRejoins.Count > 0;

    /// <summary>Hold origin territory in "here" while zoning through a tracked transition and briefly after arrival
    /// so the initial "dr" hint routes to pairs still in the old zone.</summary>
    private uint? RoomFollowHereTerritory() {
        var now = DateTime.UtcNow;
        var overridden = ResolveHereTerritoryOverride(
            pendingLeaderTravel != null, pendingLeaderTravel?.From.Territory ?? 0,
            pendingLeaderTravel != null ? (now - pendingLeaderTravel.SeenAt).TotalSeconds : 0, LeaderPendingTimeoutSeconds,
            activeLeaderHint != null, activeLeaderHint?.From.Territory ?? 0, now < travelHoldHereUntil);
        if(overridden != null) travelHoldHereActive = true;
        else if(travelHoldHereActive) { travelHoldHereActive = false; hereAt = DateTime.MinValue; }
        return overridden;
    }

    /// <summary>Compact "dr" field appended inside LeadState() while a recent zone transition is active.</summary>
    private string RoomFollowState() {
        if(activeLeaderHint == null) return string.Empty;
        if(DateTime.UtcNow >= activeLeaderHintExpires) { activeLeaderHint = null; return string.Empty; }
        return SerializeTravelHintField(activeLeaderHint);
    }

    private unsafe List<(string Uid, TravelLinkInfo Link)> CollectActiveLeaderLinks(IGameObject self, string? excludeUid = null) {
        var result = new List<(string Uid, TravelLinkInfo Link)>();
        var seenIdent = new HashSet<string>(StringComparer.Ordinal);
        void Add(string uid, TravelLinkInfo link) {
            if(link.To.Length > 0 && seenIdent.Add(link.To)) result.Add((uid, link));
        }

        foreach(var c in carries)
            if(c.On && ObjectAlive(c.Target) && RemoteFor(c.Target) is { } r)
                Add(r.Uid, new() { To = c.To, Kind = TravelLinkKind.Carry, LeaderSide = c.Slot, CarryKind = c.Kind });

        foreach(var line in leashLines) {
            if(FreeFor(line) || IsCompanion(line.Actor) || !ObjectAlive(line.Actor)) continue;
            if(RemoteFor(line.Actor) is not { LeashAcceptsMe: true } r) continue;
            var opts = (line.Balloon ? LeashOptions.Balloon : 0) | (line.CuffFront ? LeashOptions.CuffFront : 0) | (line.Crotch ? LeashOptions.Crotch : 0);
            Add(r.Uid, new() { To = IdentOf(line.Actor), Kind = TravelLinkKind.Leash, LeaderSide = line.Side, LeashFlags = opts, Skin = line.Skin, Length = line.Length });
        }

        if(tailDrag is { Pair: true, WasOn: true } drag && ObjectAlive(drag.Hold.Actor) && RemoteFor(drag.Hold.Actor) is { } tr)
            Add(tr.Uid, new() { To = IdentOf(drag.Real), Kind = TravelLinkKind.TailDrag, LeaderSide = drag.Hold.Side, Along = drag.Along });

        // Mutually agreed hand-holds: either partner may initiate a transition regardless of who last nudged WASD.
        foreach(var h in hands) {
            if(h is not { Releasing: false } || ZoneDef.All[h.Zone].Kind != ZoneKind.Hand || h.Actor == self.Address) continue;
            if(!IsPair(h.Actor) || !HandsAgreedWith(h.Actor) || RemoteFor(h.Actor) is not { } r) continue;
            var both = HoldsBoth(self.Address, h.Actor) || HoldsBoth(h.Actor, self.Address);
            Add(r.Uid, new() { To = IdentOf(h.Actor), Kind = both ? TravelLinkKind.BothHands : TravelLinkKind.Hand, LeaderSide = h.Side, PartnerSide = ZoneDef.HandSideOf(h.Zone), LeaderHeld = true });
        }
        foreach(var r in remotes.Values) {
            if(r.Owner == 0 || !HoldsMyHandOnly(r, self.Address) || !HandsAgreed(r)) continue;
            int mySide = 0, theirSide = 1;
            foreach(var rh in r.Hands) {
                if(rh is { Releasing: false } && ZoneDef.All[rh.Zone].Kind == ZoneKind.Hand && rh.Actor == self.Address) {
                    theirSide = rh.Side; mySide = ZoneDef.HandSideOf(rh.Zone); break;
                }
            }
            Add(r.Uid, new() { To = IdentOf(r.Owner), Kind = HoldsBoth(r.Owner, self.Address) ? TravelLinkKind.BothHands : TravelLinkKind.Hand, LeaderSide = mySide, PartnerSide = theirSide, LeaderHeld = false });
        }

        return FilterDownstreamLinks(result, excludeUid);
    }

    private TrackedAnchor MakeAnchorFromHint(TravelHint hint) => hint.AnchorKind switch {
        AnchorKind.HousingAethernet =>
            new(hint.AnchorKind, hint.AnchorId, hint.AnchorPos, HousingAethernetId: TryGetHousingAethernetId(hint.AnchorId, out var ha) ? ha : 0),
        AnchorKind.CityAetheryte =>
            new(hint.AnchorKind, hint.AnchorId, hint.AnchorPos, AetheryteGroup: TryGetCityAetheryteGroup(hint.AnchorId, out var g) ? g : (byte)0),
        AnchorKind.ExitRange or AnchorKind.WarpObject or AnchorKind.WarpNpc =>
            new(hint.AnchorKind, hint.AnchorId, hint.AnchorPos, DestTerritory: hint.To.Territory),
        _ => new(hint.AnchorKind, hint.AnchorId, hint.AnchorPos),
    };

    private bool TryClassifyAnchorObject(IGameObject obj, out TrackedAnchor anchor, out float maxRange) {
        anchor = default;
        maxRange = LeaderDoorTrackRange;
        if(obj.ObjectKind == ObjectKind.EventObj) {
            if(IsWhitelistedDoor(obj.BaseId)) { anchor = new(AnchorKind.Door, obj.BaseId, obj.Position); return true; }
            if(TryGetHousingAethernetId(obj.BaseId, out var haId)) { anchor = new(AnchorKind.HousingAethernet, obj.BaseId, obj.Position, HousingAethernetId: haId); return true; }
            if(TryGetFreeWarpEObj(obj.BaseId, out var w)) { anchor = new(AnchorKind.WarpObject, obj.BaseId, obj.Position, DestTerritory: w.DestTerritory); return true; }
        } else if(obj.ObjectKind == ObjectKind.Aetheryte && TryGetCityAetheryteGroup(obj.BaseId, out var aeGroup)) {
            anchor = new(AnchorKind.CityAetheryte, obj.BaseId, obj.Position, AetheryteGroup: aeGroup);
            maxRange = MathF.Max(LeaderAetheryteTrackRange, obj.HitboxRadius + 6.5f);
            return true;
        } else if(obj.ObjectKind == ObjectKind.EventNpc) {
            if(IsWhitelistedWardNpc(obj.BaseId)) { anchor = new(AnchorKind.WardEntranceNpc, obj.BaseId, obj.Position); return true; }
            if(HasFreeWarpNpc(obj.BaseId)) { anchor = new(AnchorKind.WarpNpc, obj.BaseId, obj.Position); return true; }
        }
        return false;
    }

    /// <summary>Called before SendHands() in UpdateSync() so a finished zone transition emits "dr" immediately.</summary>
    private unsafe void UpdateRoomFollowLeader() {
        var now = DateTime.UtcNow;
        if(activeLeaderHint != null && now >= activeLeaderHintExpires) activeLeaderHint = null;
        if(!config.Enabled || !config.SyncEnabled || Client.IsGPosing || !Client.IsLoggedIn) {
            pendingLeaderTravel = null; lastNearAnchor = null; leaderWasBetweenAreas = false;
            return;
        }

        var upstreamLeaderUid = roomFollow?.LeaderUid;
        var between = BetweenAreas;
        if(between && !leaderWasBetweenAreas) {
            // Leader is leaving the previous destination: drop any prior hint and leader rejoin so returning to a follower never replays it.
            activeLeaderHint = null;
            travelHoldHereUntil = default;
            doorRejoins.RemoveAll(r => r.IsLeader);
            if(lastNearAnchor != null) {
                var downstream = (now - lastNearAnchor.SeenAt).TotalSeconds <= LeaderDoorGraceSeconds && lastNearAnchor.Anchors.Count > 0
                    ? FilterDownstreamLinks(lastNearAnchor.Links, upstreamLeaderUid)
                    : null;
                if(downstream is { Count: > 0 }) {
                    lastNearAnchor.Links = downstream;
                    pendingLeaderTravel = lastNearAnchor;
                    pendingLeaderLandedAt = default;
                    Log.Warning($"[room follow] leader zoning near {pendingLeaderTravel.Anchors.Count} anchor(s) ({pendingLeaderTravel.Anchors[0].Kind}:{pendingLeaderTravel.Anchors[0].DataId}) with {downstream.Count} pair(s)");
                }
                lastNearAnchor = null;
            }
        }
        leaderWasBetweenAreas = between;

        if(Objects.LocalPlayer is not { } self) return;

        // Resolve as soon as LocalPlayer & HousingManager populate, even during fade-in (~2 s faster on outdoor loads).
        if(pendingLeaderTravel is { } pending) {
            if(!between && pendingLeaderLandedAt == default) pendingLeaderLandedAt = now;
            if((now - pending.SeenAt).TotalSeconds > LeaderPendingTimeoutSeconds) {
                pendingLeaderTravel = null;
            } else if(TryBuildLeaderHint(pending, self.Position, out var hint)) {
                activeLeaderHint = hint;
                activeLeaderHintExpires = now.AddSeconds(LeaderHintTtlSeconds);
                travelHoldHereUntil = now.AddSeconds(lastHere.Length > 0 ? 1.0 : 2.0);
                lastStateAt = DateTime.MinValue; stateLookedAt = 0; lastSentState = string.Empty;
                // Same-zone Aethernet or same-ward Main <-> Subdivision jump: unpin HoldReal/hands/carries now so neither screen drags a ghost across the map.
                if(hint.From.Territory == hint.To.Territory
                   && (hint.To.Kind is TravelDestKind.HousingAethernet or TravelDestKind.CityAethernet
                       || (hint.To.Kind == TravelDestKind.Ward && hint.From.Ward == hint.To.Ward)))
                    ReleaseWarpedPairLinks(self.Position, pending.Links);
                foreach(var (uid, info) in pending.Links)
                    RegisterTravelRejoin(uid, info.To, info, hint.To, isLeader: true);
                Log.Warning($"[room follow] leader arrived: {hint.To.Kind} via {hint.AnchorKind}:{hint.AnchorId} from={pending.From.Territory} -> terr={hint.To.Territory} ward={hint.To.Ward} room={hint.To.Room} target={hint.ToTargetId} (seq={hint.Seq}, sync={(syncUid.Length > 0 ? "ok" : "none")}, fading={between})");
                pendingLeaderTravel = null;
            } else if(!CouldPendingMatchTerritory(pending, Client.TerritoryType)) {
                // Paid Teleport to an unrelated zone: drop immediately so "here" updates without an 8 s hold.
                Log.Warning($"[room follow] cleared pending anchor (landed in unrelated territory {Client.TerritoryType})");
                pendingLeaderTravel = null;
            } else if(!between && pendingLeaderLandedAt != default && (now - pendingLeaderLandedAt).TotalSeconds > LeaderDestSettleSeconds) {
                pendingLeaderTravel = null;
            }
        }

        if(between) return;
        if(activeLeaderHint != null && !MatchesPlaceDestination(CurrentTravelPlace(), activeLeaderHint.To))
            activeLeaderHint = null;

        var tickMs = Environment.TickCount64;
        if(tickMs - lastAnchorScanMs < 200) return;
        lastAnchorScanMs = tickMs;

        var activeLinks = CollectActiveLeaderLinks(self, excludeUid: upstreamLeaderUid);
        if(activeLinks.Count == 0) {
            if(lastNearAnchor != null && (now - lastNearAnchor.SeenAt).TotalSeconds > LeaderDoorGraceSeconds) lastNearAnchor = null;
            return;
        }

        var loc = CurrentTravelPlace();
        var myPos = self.Position;
        var bestByKind = new Dictionary<AnchorKind, (float Dist, TrackedAnchor Anchor)>();
        var exitRangesByDest = new Dictionary<uint, (float Dist, TrackedAnchor Anchor)>();

        foreach(var obj in Objects) {
            if(!TryClassifyAnchorObject(obj, out var anchor, out var maxRange)) continue;
            var dist = Vector3.Distance(myPos, obj.Position);
            if(dist <= maxRange && (!bestByKind.TryGetValue(anchor.Kind, out var prev) || dist < prev.Dist))
                bestByKind[anchor.Kind] = (dist, anchor);
        }

        var portal = AgentHousingPortal.Instance();
        if(portal != null && (portal->PortalMenuAddonId != 0 || portal->WardSelectAddonId != 0 || portal->ConfirmAddonId != 0 || portal->IsAgentActive()))
            bestByKind[AnchorKind.WardPortalGate] = (0f, new(AnchorKind.WardPortalGate, PortalGateAnchorId, myPos));

        ScanNearbyExitRanges(myPos, loc.Territory, exitRangesByDest);

        // Chained leads (A -> B -> C): keep the upstream anchor while leading downstream pairs.
        if(roomFollow is { } activeRf && !bestByKind.ContainsKey(activeRf.Hint.AnchorKind)) {
            if(activeRf.Hint.AnchorKind == AnchorKind.ExitRange)
                exitRangesByDest.TryAdd(activeRf.Hint.To.Territory, (0f, MakeAnchorFromHint(activeRf.Hint)));
            else
                bestByKind[activeRf.Hint.AnchorKind] = (0f, MakeAnchorFromHint(activeRf.Hint));
        }

        if(bestByKind.Count > 0 || exitRangesByDest.Count > 0) {
            var anchors = new List<TrackedAnchor>(bestByKind.Count + exitRangesByDest.Count);
            foreach(var kv in bestByKind.Values) anchors.Add(kv.Anchor);
            foreach(var kv in exitRangesByDest.Values) anchors.Add(kv.Anchor);
            lastNearAnchor = new LeaderTravelSnapshot { From = loc, FromPos = myPos, Anchors = anchors, SeenAt = now, Links = activeLinks };
        } else if(lastNearAnchor != null && (now - lastNearAnchor.SeenAt).TotalSeconds > LeaderDoorGraceSeconds) {
            lastNearAnchor = null;
        }
    }

    private static unsafe void ScanNearbyExitRanges(
        Vector3 myPos, uint curTerritory, Dictionary<uint, (float Dist, TrackedAnchor Anchor)> bestByDest) {
        var map = ActiveExitRangeMap();
        if(map == null) return;
        foreach(var kv in *map) {
            var inst = (ExitRangeLayoutInstance*)kv.Item2.Value;
            if(inst == null || inst->TerritoryType == 0 || inst->TerritoryType == curTerritory || inst->Id.InstanceKey == 0) continue;
            if(IsResidentialWardTerritory(inst->TerritoryType) || IsResidentialWardTerritory(curTerritory)) continue;
            var scale = inst->Transform.Scale;
            var dist = Vector3.Distance(myPos, inst->Transform.Translation);
            if(dist > MathF.Max(LeaderExitRangeTrackRange, MathF.Max(MathF.Abs(scale.X), MathF.Abs(scale.Z)) + 8f)) continue;
            if(!bestByDest.TryGetValue(inst->TerritoryType, out var prev) || dist < prev.Dist)
                bestByDest[inst->TerritoryType] = (dist, new(AnchorKind.ExitRange, inst->Id.InstanceKey, myPos, DestTerritory: inst->TerritoryType));
        }
    }

    private bool CouldPendingMatchTerritory(LeaderTravelSnapshot pending, uint destTerritory) {
        if(destTerritory == pending.From.Territory) return true;
        foreach(var a in pending.Anchors) {
            var ok = a.Kind switch {
                AnchorKind.Door => (Data.GetExcelSheet<TerritoryType>()?.GetRowOrDefault(destTerritory)?.TerritoryIntendedUse.RowId ?? 0) is 13 or 14,
                AnchorKind.WardEntranceNpc or AnchorKind.WardPortalGate =>
                    WardEntryMatchesOrigin(pending.From.Territory, destTerritory) || WardExitMatchesOrigin(pending.From.Territory, destTerritory),
                AnchorKind.CityAetheryte => WardEntryMatchesOrigin(pending.From.Territory, destTerritory) || CityGroupHasTerritory(a.AetheryteGroup, destTerritory),
                AnchorKind.ExitRange or AnchorKind.WarpObject => a.DestTerritory == destTerritory,
                AnchorKind.WarpNpc => HasFreeWarpNpc(a.DataId, destTerritory),
                _ => false,
            };
            if(ok) return true;
        }
        return false;
    }

    private bool CityGroupHasTerritory(byte group, uint destTerritory) {
        if(group == 0 || Data.GetExcelSheet<Aetheryte>() is not { } sheet) return false;
        foreach(var r in sheet) if(r.AethernetGroup == group && r.Territory.RowId == destTerritory) return true;
        return false;
    }

    /// <summary>Unpin HoldReal, led placement, clones, and (for same-zone warps) hands/carries for an actor left behind at the old shard.</summary>
    private void UnpinWarpedActor(nint real, string uid, bool clearSameZoneLinks) {
        led.Remove(real);
        LetGoReal(real);
        if(CloneOf(real) is { } clone) { led.Remove(clone.Clone); ForgetClone(clone); }
        if(!clearSameZoneLinks) return;
        for(var s = 0; s < 2; s++)
            if(hands[s] is { } h && (h.Actor == real || PairOfCopy(h.Actor) == real)) hands[s] = null;
        partners.Remove(real);
        if(carriedByOwner == real) { carriedByOwner = 0; carriedLocked = false; carryNow = Array.Empty<CarryPair>(); carryEase.Clear(); }
        if(uid.Length > 0 && remotes.TryGetValue(uid, out var remote)) remote.Carry.Carries.Clear();
    }

    /// <summary>Release hands, carries, tail-drag, led placement, clones, and HoldReal for pairs left behind at the old shard on a same-zone warp.</summary>
    private unsafe void ReleaseWarpedPairLinks(Vector3 myPos, List<(string Uid, TravelLinkInfo Link)> links) {
        var warped = new HashSet<nint>();
        foreach(var (uid, info) in links) {
            if(info.To.Length > 0 && byIdent.TryGetValue(info.To, out var addr) && addr != 0) {
                warped.Add(addr);
                UnpinWarpedActor(addr, uid, clearSameZoneLinks: true);
            }
        }
        // Always check true server position (LeaderReallyAt), never HoldReal's visual GameObject.Position.
        bool IsWarped(nint real) => warped.Contains(real) || LeaderReallyAt(real) is not { } sp || Vector3.Distance(myPos, sp) > 10f;

        for(var s = 0; s < 2; s++) {
            if(hands[s] is { } h && ZoneDef.All[h.Zone].Kind == ZoneKind.Hand) {
                var real = PairOfCopy(h.Actor) is var r and not 0 ? r : h.Actor;
                if(IsWarped(real)) UnpinWarpedActor(real, string.Empty, clearSameZoneLinks: true);
            }
        }
        for(var i = carries.Count - 1; i >= 0; i--) {
            if(!IsWarped(carries[i].Target)) continue;
            UnpinWarpedActor(carries[i].Target, string.Empty, clearSameZoneLinks: false);
            carries.RemoveAt(i);
            carryNow = Array.Empty<CarryPair>();
            carryEase.Clear();
        }
        if(tailDrag is { } td && IsWarped(td.Real)) {
            UnpinWarpedActor(td.Real, string.Empty, clearSameZoneLinks: true);
            tailDrag = null;
        }
    }

    private bool TryBuildLeaderHint(LeaderTravelSnapshot pending, Vector3 destPos, out TravelHint hint) {
        hint = null!;
        var loc = CurrentTravelPlace();
        (TrackedAnchor Anchor, TravelDestKind Kind, uint TargetId)? resolved = null;

        // 1. Ward entry, ward-to-ward switch, or same-ward Main <-> Subdivision jump ("Travel to ward with apartment/estate").
        if(IsResidentialWardTerritory(loc.Territory) && loc.IsOutside && loc.Room == 0 && loc.Ward >= 0
           && WardEntryMatchesOrigin(pending.From.Territory, loc.Territory)
           && (pending.FindAnchor(AnchorKind.WardEntranceNpc) ?? pending.FindAnchor(AnchorKind.CityAetheryte) ?? pending.FindAnchor(AnchorKind.WardPortalGate)) is { } wardA) {
            var destShard = ResolveNearestHousingAethernet(loc.Territory, destPos);
            var sameWardSubJump = loc.Territory == pending.From.Territory && loc.Ward == pending.From.Ward
                && destShard != 0 && destShard != ResolveNearestHousingAethernet(pending.From.Territory, pending.FromPos)
                && Vector3.Distance(destPos, pending.FromPos) > 40f;
            if(loc.Territory != pending.From.Territory || loc.Ward != pending.From.Ward || sameWardSubJump)
                resolved = (wardA, TravelDestKind.Ward, destShard);
        }

        // 2. Residential ward exit.
        else if(WardExitMatchesOrigin(pending.From.Territory, loc.Territory)
                && (pending.FindAnchor(AnchorKind.WardEntranceNpc) ?? pending.FindAnchor(AnchorKind.WardPortalGate)) is { } exitWardA)
            resolved = (exitWardA, TravelDestKind.WardExit, 0);

        // 3. Intra-ward Housing Aethernet warp.
        else if(pending.FindAnchor(AnchorKind.HousingAethernet) is { } haA
                && loc.Territory == pending.From.Territory && loc.IsOutside && loc.Room == 0 && loc.Ward >= 0 && loc.Ward == pending.From.Ward
                && Vector3.Distance(destPos, pending.FromPos) > 10f
                && FindNearestShard(destPos, 18f, housing: true) is var destHa && destHa != 0 && destHa != haA.HousingAethernetId)
            resolved = (haA, TravelDestKind.HousingAethernet, destHa);

        // 4. Housing door transition.
        else if(pending.FindAnchor(AnchorKind.Door) is { } doorA
                && (loc.Territory != pending.From.Territory || loc.HouseId != pending.From.HouseId || loc.Room != pending.From.Room)
                && loc.Kind != TravelDestKind.Unknown)
            resolved = (doorA, loc.Kind, 0);

        // 5. City Aethernet warp.
        else if(pending.FindAnchor(AnchorKind.CityAetheryte) is { AetheryteGroup: > 0 } aeA
                && (loc.Territory != pending.From.Territory || Vector3.Distance(destPos, pending.FromPos) > 12f)
                && ResolveCityAethernetDestination(aeA.AetheryteGroup, aeA.DataId, loc.Territory, destPos) is var destAe && destAe != 0)
            resolved = (aeA, TravelDestKind.CityAethernet, destAe);

        // 6. General free Lumina Warp EventObj/EventNpc or walk-through ExitRange zone line.
        else if(loc.Territory != 0 && loc.Territory != pending.From.Territory) {
            if(pending.FindAnchor(AnchorKind.WarpObject, loc.Territory) is { } woA)
                resolved = (woA, TravelDestKind.ZoneWarp, 0);
            else if(pending.FindAnchor(AnchorKind.WarpNpc) is { } wnA && HasFreeWarpNpc(wnA.DataId, loc.Territory))
                resolved = (wnA, TravelDestKind.ZoneWarp, 0);
            else if(pending.FindAnchor(AnchorKind.ExitRange, loc.Territory) is { } erA)
                resolved = (erA, TravelDestKind.ZoneLine, 0);
        }

        if(resolved is not { } r) return false;

        // Seed seq from Unix seconds since 2023-11 so reloading the leader never resets seq below a follower's last seen value.
        var seqFloor = (int)Math.Clamp(DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 1_700_000_000L, 1L, MaxRoomSeq - 1000);
        travelHintSeq = travelHintSeq >= seqFloor ? (travelHintSeq >= MaxRoomSeq ? 1 : travelHintSeq + 1) : seqFloor;
        var links = new List<TravelLinkInfo>(pending.Links.Count);
        foreach(var (_, info) in pending.Links) links.Add(info);
        hint = new TravelHint {
            Seq = travelHintSeq,
            AnchorKind = r.Anchor.Kind,
            From = pending.From,
            To = loc with { Kind = r.Kind },
            AnchorId = r.Anchor.DataId,
            AnchorPos = r.Anchor.Pos,
            ToTargetId = r.TargetId,
            Links = links,
        };
        return true;
    }

    // ------------------------------------------------------------------ follower side (opt-in, consent-safe, YesAlready-safe)

    private sealed class ActiveRoomFollow {
        public string LeaderUid = string.Empty;
        public string LeaderIdent = string.Empty;
        public TravelHint Hint = null!;
        public TravelLinkInfo MyLink = null!;
        public Vector3 WalkGoal;
        public Vector3 FallbackExitCenter;
        public bool HasFallbackExitCenter;
        public bool ShouldWalk;
        public DateTime StartedAt;
        public DateTime InteractStartedAt;
        public DateTime DialogStartedAt;
        public DateTime ZoneStartedAt;
        public DateTime LastActionAt;
        public bool WeInteracted;
        public bool AwaitingRoomConfirm;
        public bool AwaitingWardConfirm;
        public ushort LastMansionAddonId;
        public ushort LastPortalAddonId;
        public bool SawBetweenAreas;
        public int TalkClicks;
    }

    private const float FollowerMaxStartDistance = 16f;
    private const float FollowerAetheryteStartDistance = 22f;
    private const float FollowerDoorApproachDist = 3.2f;
    private const float FollowerDoorMatchRadius = 3.5f;
    private const float FollowerDoorInteractRange = 6.0f;
    private const double WalkToDoorTimeoutSeconds = 15.0;
    private const double InteractTimeoutSeconds = 5.0;
    private const double DialogTimeoutSeconds = 14.0;
    private const double ZoneWaitTimeoutSeconds = 20.0;
    private const double DialogCallbackMinIntervalMs = 250.0;
    private const double RecentLeaderWindowSeconds = 35.0;
    private const int MaxTalkClicks = 6;

    private readonly SeqDeduplicator roomFollowSeq = new();
    private readonly Dictionary<string, (DateTime SeenAt, string Ident)> recentLeaders = new(StringComparer.Ordinal);
    private ActiveRoomFollow? roomFollow;
    private DateTime lastTravelHintDiagAt;

    /// <summary>Called on every authorized "state" message in Sync.cs before missing-actor rejection so hints arrive after the leader zones out.</summary>
    private void ReceiveDoorHint(string uid, JsonElement root) {
        if(!config.Enabled || SenderAccess(uid) == PairAccess.None) return;
        if(!root.TryGetProperty("d", out var d) || d.ValueKind != JsonValueKind.Object) return;
        if(!d.TryGetProperty("dr", out var dr) || dr.ValueKind != JsonValueKind.Object) return;
        if(!TryParseTravelHint(dr, out var hint)) {
            if(config.FollowThroughDoors && (DateTime.UtcNow - lastTravelHintDiagAt).TotalSeconds > 5) {
                lastTravelHintDiagAt = DateTime.UtcNow;
                Log.Warning($"[room follow] failed to parse travel hint from {uid}: {dr.GetRawText()}");
            }
            return;
        }
        var mine = MyIdent();
        if(mine.Length == 0) return;

        TravelLinkInfo? myLink = null;
        foreach(var link in hint.Links)
            if(string.Equals(link.To, mine, StringComparison.Ordinal)) { myLink = link; break; }
        if(myLink == null) return;

        // Always consume seq even when FollowThroughDoors is off so re-enabling the toggle never replays an older hint.
        if(!roomFollowSeq.TryAccept(uid, hint.Seq, out var prevSeq)) {
            if(config.FollowThroughDoors && hint.Seq < prevSeq && (DateTime.UtcNow - lastTravelHintDiagAt).TotalSeconds > 5) {
                lastTravelHintDiagAt = DateTime.UtcNow;
                Log.Warning($"[room follow] ignored stale travel hint seq={hint.Seq} < prev={prevSeq} from {uid}");
            }
            return;
        }
        if(!config.FollowThroughDoors || !config.WalkWithPair || walkHook == null) return;

        var now = DateTime.UtcNow;
        if(!recentLeaders.TryGetValue(uid, out var recent) || (now - recent.SeenAt).TotalSeconds > RecentLeaderWindowSeconds) {
            Log.Warning($"[room follow] ignored travel hint seq={hint.Seq} from {uid} - not recently led by them");
            return;
        }
        if(DoorFollowUnsafeNow() || BetweenAreas || Objects.LocalPlayer is not { } self) {
            Log.Warning($"[room follow] ignored travel hint seq={hint.Seq} from {uid} - unsafe/zoning/not logged in");
            return;
        }

        var loc = CurrentTravelPlace();
        if(AtTravelDestination(loc, hint, sawBetweenAreas: false)) {
            Log.Warning($"[room follow] skipped hint seq={hint.Seq} from {uid} - already at {hint.To.Kind} (terr={loc.Territory}, ward={loc.Ward}, target={hint.ToTargetId})");
            return;
        }
        if(loc.Territory != hint.From.Territory || loc.Room != hint.From.Room || (hint.From.Ward >= 0 && loc.Ward != hint.From.Ward)) {
            Log.Warning($"[room follow] ignored travel hint seq={hint.Seq} from {uid} - location mismatch (here terr={loc.Territory} ward={loc.Ward} room={loc.Room}, hint terr={hint.From.Territory} ward={hint.From.Ward} room={hint.From.Room})");
            return;
        }
        var maxStart = hint.AnchorKind is AnchorKind.CityAetheryte or AnchorKind.ExitRange ? FollowerAetheryteStartDistance : FollowerMaxStartDistance;
        if(Vector3.Distance(self.Position, hint.AnchorPos) > maxStart) {
            Log.Warning($"[room follow] anchor {hint.AnchorKind}:{hint.AnchorId} is {Vector3.Distance(self.Position, hint.AnchorPos):0.0} m away (over {maxStart:0} m) - skipped");
            return;
        }
        if(!IsWhitelistedAnchor(hint)) {
            Log.Warning($"[room follow] ignored hint seq={hint.Seq} - anchor {hint.AnchorKind}:{hint.AnchorId} not verified locally");
            return;
        }

        // Chained followers (A -> B -> C): snapshot downstream pairs so they follow us across the same anchor.
        var downstreamLinks = CollectActiveLeaderLinks(self, excludeUid: uid);
        if(downstreamLinks.Count > 0) {
            lastNearAnchor = new LeaderTravelSnapshot {
                From = loc, FromPos = self.Position, Anchors = new() { MakeAnchorFromHint(hint) }, SeenAt = now, Links = downstreamLinks,
            };
        }

        RegisterTravelRejoin(uid, recent.Ident, myLink, hint.To, isLeader: false);
        EndLeaderCopy();
        if(recent.Ident.Length > 0 && byIdent.TryGetValue(recent.Ident, out var leaderAddr) && leaderAddr != 0)
            UnpinWarpedActor(leaderAddr, uid, clearSameZoneLinks: hint.From.Territory == hint.To.Territory);

        var portalAlreadyOpen = hint.AnchorKind == AnchorKind.WardPortalGate && AnyTravelDialogVisible();
        var walkGoal = hint.AnchorPos;
        var hasFallback = false;
        Vector3 fallbackCenter = default;
        if(hint.AnchorKind == AnchorKind.WardPortalGate && !portalAlreadyOpen) {
            var dir = (hint.AnchorPos - self.Position) with { Y = 0 };
            if(dir.LengthSquared() > 0.04f) walkGoal = hint.AnchorPos + Vector3.Normalize(dir) * 1.2f;
        } else if(hint.AnchorKind == AnchorKind.ExitRange && TryFindActiveExitRange(hint.AnchorId, hint.To.Territory, hint.AnchorPos, out fallbackCenter)) {
            hasFallback = true;
            var towardBox = (fallbackCenter - hint.AnchorPos) with { Y = 0 };
            var appr = (hint.AnchorPos - self.Position) with { Y = 0 };
            var pushDir = towardBox.LengthSquared() > 0.04f ? Vector3.Normalize(towardBox)
                : appr.LengthSquared() > 0.04f ? Vector3.Normalize(appr) : Vector3.Zero;
            walkGoal = hint.AnchorPos + pushDir * 1.5f;
        }

        roomFollow = new ActiveRoomFollow {
            LeaderUid = uid,
            LeaderIdent = recent.Ident,
            Hint = hint,
            MyLink = myLink,
            WalkGoal = walkGoal,
            FallbackExitCenter = fallbackCenter,
            HasFallbackExitCenter = hasFallback,
            WeInteracted = portalAlreadyOpen,
            StartedAt = now,
            DialogStartedAt = portalAlreadyOpen ? now : default,
        };
        // Already in the target ward (e.g. leader used "Travel to ward with apartment" into this ward's Subdivision):
        // skip HousingSelectBlock and hop directly via the nearest HousingAethernet shard.
        if(hint.To.Kind == TravelDestKind.Ward && hint.ToTargetId != 0 && MatchesPlaceDestination(loc, hint.To)) {
            if(!TryStartSubdivisionHop(roomFollow, loc, self.Position, now)) {
                CancelRoomFollow($"no nearby HousingAethernet shard for ward {loc.Ward + 1} subdivision hop", clearRejoin: true);
                return;
            }
            return;
        }
        Log.Warning($"[room follow] following {uid} via {hint.AnchorKind}:{hint.AnchorId} -> {hint.To.Kind} (terr={hint.To.Territory}, ward={hint.To.Ward}, room={hint.To.Room}, target={hint.ToTargetId}, seq={hint.Seq}, open={portalAlreadyOpen})");
    }

    private bool TryStartSubdivisionHop(ActiveRoomFollow rf, TravelPlace loc, Vector3 selfPos, DateTime now) {
        var (shardObj, nearShardId) = FindNearestHousingAethernetObject(selfPos, 65f);
        if(shardObj == null) return false;
        var targetShard = rf.Hint.ToTargetId;
        rf.Hint = new TravelHint {
            Seq = rf.Hint.Seq,
            AnchorKind = AnchorKind.HousingAethernet,
            From = loc,
            To = loc with { Kind = TravelDestKind.HousingAethernet },
            AnchorId = shardObj.BaseId,
            AnchorPos = shardObj.Position,
            ToTargetId = targetShard,
            Links = rf.Hint.Links,
        };
        rf.WalkGoal = shardObj.Position;
        rf.HasFallbackExitCenter = false;
        rf.WeInteracted = false;
        rf.SawBetweenAreas = false;
        rf.AwaitingRoomConfirm = rf.AwaitingWardConfirm = false;
        rf.TalkClicks = 0;
        rf.StartedAt = now;
        rf.InteractStartedAt = rf.DialogStartedAt = rf.ZoneStartedAt = rf.LastActionAt = default;
        Log.Warning($"[room follow] ward {loc.Ward + 1} shard {nearShardId} != target {targetShard} - hopping via HousingAethernet:{shardObj.BaseId}");
        return true;
    }

    private void RecordRecentLeaders() {
        if(Objects.LocalPlayer is not { } self) return;
        var now = DateTime.UtcNow;
        foreach(var remote in remotes.Values) {
            if(remote.Owner == 0) continue;
            var ledByThem = (followingPair && followedOwner == remote.Owner)
                || CarriesMe(remote) || LeashedBy(remote.Owner) || DragsMyTail(remote, self.Address)
                || ((HoldsMyHandOnly(remote, self.Address) || IHoldHandOf(remote.Owner)) && HandsAgreed(remote));
            if(!ledByThem) continue;
            var ident = IdentOf(remote.Owner);
            if(ident.Length == 0 && syncPeers.TryGetValue(remote.Uid, out var peer)) ident = peer.Ident;
            recentLeaders[remote.Uid] = (now, ident);
        }
        if(recentLeaders.Count > 32) {
            foreach(var key in new List<string>(recentLeaders.Keys))
                if((now - recentLeaders[key].SeenAt).TotalSeconds > RecentLeaderWindowSeconds * 2) recentLeaders.Remove(key);
        }
    }

    /// <summary>Called once per frame inside UpdateWalkWithPair(): advances follower state and cross-zone rejoin.</summary>
    private void RoomFollowTick() {
        UpdateRoomFollow();
        RetakeDoorLinks();
    }

    /// <summary>Priority-ladder follower tick (YesAlready-safe; no manual phase transitions to desync).</summary>
    private unsafe void UpdateRoomFollow() {
        RecordRecentLeaders();
        if(roomFollow is not { } rf) return;
        rf.ShouldWalk = false;

        // Hard safety gates checked every frame.
        if(!config.Enabled || !config.FollowThroughDoors || !config.WalkWithPair || walkHook == null) { CancelRoomFollow("setting disabled", clearRejoin: true); return; }
        if(SenderAccess(rf.LeaderUid) == PairAccess.None) { CancelRoomFollow("leader disconnected or paused", clearRejoin: true); return; }
        if(DoorFollowUnsafeNow()) { CancelRoomFollow("blocked by combat, duty, cutscene, crafting, gathering, mount, or GPose", clearRejoin: true); return; }
        if(userMovedAt > rf.StartedAt.AddSeconds(0.15)) { CancelRoomFollow("manual movement input", clearRejoin: true); return; }
        if(GameInFront() && KeyDown(VirtualKey.ESCAPE)) { CancelRoomFollow("Escape pressed", clearRejoin: true); return; }

        var now = DateTime.UtcNow;
        var between = BetweenAreas;

        // Guard 1: manual teleport / zone change before reaching the anchor (ExitRange triggers BetweenAreas directly).
        if(!rf.WeInteracted && (between || Client.TerritoryType != rf.Hint.From.Territory)) {
            if(rf.Hint.AnchorKind == AnchorKind.ExitRange && between) {
                rf.WeInteracted = true;
                Log.Warning("[room follow] crossed ExitRange zone line - waiting for zone");
            } else {
                CancelRoomFollow("zone changed before reaching anchor", clearRejoin: true);
                return;
            }
        }

        // Guard 2: currently loading across areas.
        if(between) {
            rf.SawBetweenAreas = true;
            if(rf.ZoneStartedAt == default) rf.ZoneStartedAt = now;
            if((now - rf.ZoneStartedAt).TotalSeconds > ZoneWaitTimeoutSeconds)
                CancelRoomFollow("timed out waiting for zone transition", clearRejoin: true);
            return;
        }

        // Guard 3: arrived or landed somewhere unexpected after BetweenAreas.
        if(Objects.LocalPlayer is not { } self) return;
        var loc = CurrentTravelPlace();
        if(AtTravelDestination(loc, rf.Hint, rf.SawBetweenAreas)) { FinishRoomFollowSuccess(rf); return; }
        if(rf.SawBetweenAreas) {
            // HousingSelectBlock always drops guests in Main Division; if leader landed in Subdivision (or another shard),
            // automatically chain a second hop via the Main Division entrance Aethernet shard.
            if(rf.Hint.To.Kind == TravelDestKind.Ward && rf.Hint.ToTargetId != 0 && MatchesPlaceDestination(loc, rf.Hint.To)) {
                if(TryStartSubdivisionHop(rf, loc, self.Position, now)) return;
                if((now - rf.ZoneStartedAt).TotalSeconds <= ZoneWaitTimeoutSeconds) return;
            }
            CancelRoomFollow($"landed in unexpected location (terr={loc.Territory}, ward={loc.Ward}, house={loc.HouseId}, room={loc.Room})", clearRejoin: true);
            return;
        }

        // Step 4: travel dialog open (or NPC Talk box after we interacted) -> handle it; or mid-dialog transition gap -> wait.
        var talkOpen = rf.WeInteracted && !IsWalkThroughAnchor(rf.Hint.AnchorKind) && GetReadyAddon<AddonTalk>("Talk") != null;
        if(AnyTravelDialogVisible() || talkOpen) {
            rf.WeInteracted = true;
            if(rf.DialogStartedAt == default) { rf.DialogStartedAt = now; rf.LastActionAt = default; }
            if((now - rf.DialogStartedAt).TotalSeconds > DialogTimeoutSeconds)
                CancelRoomFollow("timed out handling travel dialog", clearRejoin: true);
            else if((now - rf.LastActionAt).TotalMilliseconds >= DialogCallbackMinIntervalMs)
                HandleTravelDialog(rf, now);
            return;
        }
        if(rf.DialogStartedAt != default) {
            if((now - rf.DialogStartedAt).TotalSeconds > DialogTimeoutSeconds)
                CancelRoomFollow("timed out handling travel dialog", clearRejoin: true);
            return;
        }

        // Step 5: walk-through anchors (WardPortalGate / ExitRange) keep walking until dialog or BetweenAreas triggers.
        if(IsWalkThroughAnchor(rf.Hint.AnchorKind)) {
            if((now - rf.StartedAt).TotalSeconds > WalkToDoorTimeoutSeconds) { CancelRoomFollow("timed out walking to anchor", clearRejoin: true); return; }
            if(rf.Hint.AnchorKind == AnchorKind.ExitRange && rf.HasFallbackExitCenter && FlatDistance(self.Position, rf.WalkGoal) < 1.0f) {
                rf.WalkGoal = rf.FallbackExitCenter;
                rf.HasFallbackExitCenter = false;
            }
            rf.ShouldWalk = true;
            return;
        }

        // Step 6: clickable anchor -> interact once within approach distance, else walk toward it.
        var anchorObj = FindMatchingAnchorObject(rf.Hint);
        var approachDist = anchorObj != null ? MathF.Max(FollowerDoorApproachDist, anchorObj.HitboxRadius + 2.5f) : FollowerDoorApproachDist;
        var flatDist = FlatDistance(self.Position, rf.Hint.AnchorPos);
        if(flatDist <= approachDist && MathF.Abs(self.Position.Y - rf.Hint.AnchorPos.Y) <= 3.5f) {
            if(rf.InteractStartedAt == default) {
                rf.InteractStartedAt = now;
                rf.LastActionAt = default;
                Log.Warning($"[room follow] reached {rf.Hint.AnchorKind}:{rf.Hint.AnchorId} ({flatDist:0.0} m) - interacting");
            }
            if((now - rf.InteractStartedAt).TotalSeconds > InteractTimeoutSeconds) { CancelRoomFollow("timed out interacting with anchor", clearRejoin: true); return; }
            if((now - rf.LastActionAt).TotalMilliseconds < 700) return;
            if(!IsWhitelistedAnchor(rf.Hint)) { CancelRoomFollow("anchor not verified", clearRejoin: true); return; }
            if(anchorObj == null || Vector3.Distance(anchorObj.Position, self.Position) > MathF.Max(FollowerDoorInteractRange, anchorObj.HitboxRadius + 4.5f)) return;
            var ts = TargetSystem.Instance();
            if(ts == null) return;
            rf.WeInteracted = true;
            rf.LastActionAt = now;
            ts->InteractWithObject((GameObjectStruct*)anchorObj.Address, false);
            Log.Warning($"[room follow] interacted with {rf.Hint.AnchorKind}:{anchorObj.BaseId}");
            return;
        }

        if((now - rf.StartedAt).TotalSeconds > WalkToDoorTimeoutSeconds) { CancelRoomFollow("timed out walking to anchor", clearRejoin: true); return; }
        rf.ShouldWalk = true;
    }

    private IGameObject? FindMatchingAnchorObject(TravelHint hint) {
        if(!IsWhitelistedAnchor(hint)) return null;
        var expectedKind = ExpectedObjectKind(hint.AnchorKind);
        IGameObject? best = null;
        var bestDist = FollowerDoorMatchRadius;
        foreach(var obj in Objects) {
            if(obj.ObjectKind != expectedKind || obj.BaseId != hint.AnchorId) continue;
            var dist = Vector3.Distance(obj.Position, hint.AnchorPos);
            if(dist <= bestDist) { bestDist = dist; best = obj; }
        }
        return best;
    }

    private unsafe void HandleTravelDialog(ActiveRoomFollow rf, DateTime now) {
        var texts = GetTravelTexts();

        // 1. SelectYesno (checked first because confirmation modals open over MansionSelectRoom / HousingSelectBlock).
        if(GetReadyAddon<AddonSelectYesno>("SelectYesno") is var yesno && yesno != null) {
            var prompt = NormalizeDialogText(ReadAtkValueString(yesno->AtkUnitBase.AtkValues, yesno->AtkUnitBase.AtkValuesCount, 0));
            if(MatchesExpectedYesno(rf, yesno, prompt, texts)) {
                FireCallback(&yesno->AtkUnitBase, true, 0);
                rf.LastActionAt = now;
                rf.AwaitingRoomConfirm = rf.AwaitingWardConfirm = false;
                Log.Warning($"[room follow] confirmed SelectYesno ('{prompt}')");
            }
            return;
        }

        // 2. SelectString (housing doors, city Aetheryte, residential portal, Housing Aethernet, free Warp menus).
        if(GetReadyAddon<AddonSelectString>("SelectString") is var selectStr && selectStr != null) {
            var count = Math.Clamp(selectStr->PopupMenu.EntryCount, 0, 32);
            string? targetPlace = null;
            HashSet<string>? wanted = null;
            if(rf.Hint.To.Kind == TravelDestKind.HousingAethernet) {
                targetPlace = Data.GetExcelSheet<HousingAethernet>()?.GetRowOrDefault(rf.Hint.ToTargetId)?.PlaceName.ValueNullable?.Name.ExtractText() ?? string.Empty;
                if(targetPlace.Length == 0) {
                    FireCallback(&selectStr->AtkUnitBase, true, -1);
                    CancelRoomFollow($"unknown HousingAethernet target {rf.Hint.ToTargetId}", clearRejoin: true);
                    return;
                }
            } else if(rf.Hint.To.Kind != TravelDestKind.ZoneWarp && (!texts.Select.TryGetValue(rf.Hint.To.Kind, out wanted) || wanted.Count == 0)) {
                CancelRoomFollow("no localized SelectString target for destination", clearRejoin: true);
                return;
            }

            var matched = -1;
            var seen = new List<string>(count);
            for(var i = 0; i < count; i++) {
                var ptr = selectStr->PopupMenu.EntryNames[i].Value;
                if(ptr == null) continue;
                var raw = MemoryHelper.ReadSeStringNullTerminated((nint)ptr).TextValue;
                seen.Add(raw);
                var hit = rf.Hint.To.Kind switch {
                    TravelDestKind.HousingAethernet => MatchesHousingAethernetEntry(raw, targetPlace!),
                    TravelDestKind.ZoneWarp => MatchesFreeWarpText(rf.Hint, NormalizeDialogText(raw), question: false),
                    _ => wanted!.Contains(NormalizeDialogText(raw)),
                };
                if(hit) { matched = i; break; }
            }
            if(matched >= 0) {
                FireCallback(&selectStr->AtkUnitBase, true, matched);
                rf.LastActionAt = now;
                Log.Warning($"[room follow] picked SelectString row {matched} for {rf.Hint.To.Kind}");
            } else {
                Log.Warning($"[room follow] SelectString miss for {rf.Hint.To.Kind} (target={rf.Hint.ToTargetId}); entries=[{string.Join(" | ", seen)}]");
                FireCallback(&selectStr->AtkUnitBase, true, -1);
                var note = rf.Hint.To.Kind switch {
                    TravelDestKind.Workshop => "[Slappy & Grabby] Couldn't follow into the company workshop (no free company access).",
                    TravelDestKind.Ward => "[Slappy & Grabby] Couldn't open the residential district ward menu (district not unlocked).",
                    TravelDestKind.CityAethernet => "[Slappy & Grabby] Couldn't open the Aethernet menu.",
                    _ => "[Slappy & Grabby] Couldn't find the matching travel option.",
                };
                CancelRoomFollow("matching SelectString entry absent", clearRejoin: true, userNote: note);
            }
            return;
        }

        // 3. HousingSelectBlock (Residential District ward picker, backed by AgentHousingPortal).
        if(GetReadyAddon<AtkUnitBase>("HousingSelectBlock") is var wardBlock && wardBlock != null) {
            if(rf.Hint.To.Kind != TravelDestKind.Ward || rf.Hint.To.Ward < 0 || rf.Hint.To.Ward >= HousingMaxWards) {
                FireCallback(wardBlock, true, -2);
                CancelRoomFollow("HousingSelectBlock opened for non-ward destination", clearRejoin: true);
                return;
            }
            var portal = AgentHousingPortal.Instance();
            if(portal == null) return;
            if(portal->SelectedWardIndex != rf.Hint.To.Ward) {
                FireCallback(wardBlock, false, 1, rf.Hint.To.Ward);
                rf.LastActionAt = now.AddMilliseconds(150);
                Log.Warning($"[room follow] selecting HousingSelectBlock ward {rf.Hint.To.Ward + 1} (index {rf.Hint.To.Ward})");
                return;
            }
            rf.AwaitingWardConfirm = true;
            rf.LastPortalAddonId = wardBlock->Id;
            FireCallback(wardBlock, false, 0);
            rf.LastActionAt = now;
            Log.Warning($"[room follow] travelling to HousingSelectBlock ward {rf.Hint.To.Ward + 1}");
            return;
        }

        // 4. TelepotTown (City/Housing Aethernet map/list, backed by AgentTelepotTown).
        if(GetReadyAddon<AtkUnitBase>("TelepotTown") is var telepot && telepot != null) {
            if(rf.Hint.To.Kind is not (TravelDestKind.CityAethernet or TravelDestKind.HousingAethernet)) {
                FireCallback(telepot, true, -1);
                CancelRoomFollow("TelepotTown opened for non-Aethernet destination", clearRejoin: true);
                return;
            }
            var agent = AgentTelepotTown.Instance();
            if(agent == null || agent->Data == null || agent->Data->AetheryteCount == 0) return;
            var entries = agent->Data->Entries;
            var count = Math.Min((int)agent->Data->AetheryteCount, entries.Length);
            ushort wantedPlaceId = rf.Hint.To.Kind == TravelDestKind.HousingAethernet
                ? (ushort)(Data.GetExcelSheet<HousingAethernet>()?.GetRowOrDefault(rf.Hint.ToTargetId)?.PlaceName.RowId ?? 0) : (ushort)0;

            var foundIdx = -1;
            var currentIdx = agent->Data->CurrentAetheryte;
            for(var i = 0; i < count; i++) {
                var e = entries[i];
                var match = rf.Hint.To.Kind == TravelDestKind.CityAethernet
                    ? e.AetheryteId == rf.Hint.ToTargetId
                    : wantedPlaceId != 0 && e.PlaceNameId == wantedPlaceId;
                if(!match) continue;
                foundIdx = i;
                // FFXIV does not clear Entries[i].IsCurrent between TelepotTown opens; compare CurrentAetheryte instead.
                if(i == currentIdx) {
                    Log.Warning($"[room follow] TelepotTown entry {i} is CurrentAetheryte (already at target {rf.Hint.ToTargetId})");
                    FireCallback(telepot, true, -1);
                    FinishRoomFollowSuccess(rf);
                    return;
                }
                if(rf.Hint.To.Kind == TravelDestKind.CityAethernet && (e.IsLocked || e.IsUnusable)) {
                    FireCallback(telepot, true, -1);
                    CancelRoomFollow($"Aethernet target {rf.Hint.ToTargetId} locked or unusable", clearRejoin: true,
                        userNote: "[Slappy & Grabby] Couldn't follow through the Aethernet (destination not attuned).");
                    return;
                }
                break;
            }
            if(foundIdx < 0) {
                FireCallback(telepot, true, -1);
                CancelRoomFollow($"Aethernet target {rf.Hint.ToTargetId} not found in TelepotTown", clearRejoin: true,
                    userNote: "[Slappy & Grabby] Couldn't find the matching Aethernet destination.");
                return;
            }
            agent->TeleportToAetheryte((byte)foundIdx);
            rf.LastActionAt = now.AddMilliseconds(350);
            Log.Warning($"[room follow] selected TelepotTown entry {foundIdx} for target {rf.Hint.ToTargetId} (current={currentIdx})");
            return;
        }

        // 5. MansionSelectRoom (FC private chambers or apartment room picker).
        if(GetReadyAddon<AtkUnitBase>("MansionSelectRoom") is var mansion && mansion != null) {
            if(rf.Hint.To.Kind != TravelDestKind.PrivateRoom || !TryGetRoomTabAndSlot(rf.Hint.To.Room, out var targetTab, out _)) {
                FireCallback(mansion, true, -1);
                CancelRoomFollow("MansionSelectRoom opened for non-room destination", clearRejoin: true);
                return;
            }
            if(mansion->AtkValues == null || mansion->AtkValuesCount < 222 || mansion->AtkValues[0].UInt != 4) return;
            var existingSections = mansion->AtkValues[5].UInt;
            if(targetTab < 0 || (uint)targetTab >= existingSections) {
                FireCallback(mansion, true, -1);
                CancelRoomFollow($"target tab {targetTab} out of range ({existingSections})", clearRejoin: true,
                    userNote: $"[Slappy & Grabby] Couldn't find room #{rf.Hint.To.Room:000}.");
                return;
            }
            var currentTab = mansion->AtkValues[1].Int;
            if(currentTab != targetTab) {
                FireCallback(mansion, false, 1, targetTab);
                rf.LastActionAt = now;
                Log.Warning($"[room follow] switching MansionSelectRoom tab {currentTab} -> {targetTab}");
                return;
            }
            var sectionRooms = Math.Min((int)mansion->AtkValues[41].UInt, MansionRoomsPerSection);
            var localName = Objects.LocalPlayer?.Name.TextValue ?? string.Empty;
            for(var slot = 0; slot < sectionRooms; slot++) {
                var baseIdx = 42 + slot * 12;
                var roomStr = ReadAtkValueString(mansion->AtkValues, mansion->AtkValuesCount, baseIdx + 3).Trim();
                if(!int.TryParse(roomStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedRoom) || parsedRoom != rf.Hint.To.Room) continue;
                var accessState = mansion->AtkValues[baseIdx].UInt;
                var ownerStr = ReadAtkValueString(mansion->AtkValues, mansion->AtkValuesCount, baseIdx + 4).Trim();
                if(!IsRoomSlotEnterable(accessState, ownerStr, localName)) {
                    FireCallback(mansion, true, -1);
                    CancelRoomFollow($"room #{rf.Hint.To.Room:000} locked or vacant (access={accessState})", clearRejoin: true,
                        userNote: $"[Slappy & Grabby] Couldn't enter room #{rf.Hint.To.Room:000} (room is locked).");
                    return;
                }
                rf.AwaitingRoomConfirm = true;
                rf.LastMansionAddonId = mansion->Id;
                FireCallback(mansion, false, 0, slot);
                rf.LastActionAt = now;
                Log.Warning($"[room follow] selected MansionSelectRoom slot {slot} for room #{rf.Hint.To.Room:000}");
                return;
            }
            FireCallback(mansion, true, -1);
            CancelRoomFollow($"room #{rf.Hint.To.Room:000} not found in tab {targetTab}", clearRejoin: true,
                userNote: $"[Slappy & Grabby] Couldn't find room #{rf.Hint.To.Room:000}.");
            return;
        }

        // 6. Talk (NPC intro textbox shown before SelectString / SelectYesno, e.g. Ferry Skippers).
        // Checked last because Talk often stays visible behind SelectString / SelectYesno.
        if(rf.WeInteracted && !IsWalkThroughAnchor(rf.Hint.AnchorKind)
           && GetReadyAddon<AddonTalk>("Talk") is var talk && talk != null && !talk->ShouldIgnoreInputs()) {
            if(rf.TalkClicks >= MaxTalkClicks) {
                CancelRoomFollow("too many Talk dialogue pages", clearRejoin: true);
                return;
            }
            if(AdvanceTalk(talk)) {
                rf.TalkClicks++;
                rf.LastActionAt = now;
                Log.Warning($"[room follow] advanced Talk dialog ({rf.TalkClicks}/{MaxTalkClicks})");
            }
        }
    }

    private void FinishRoomFollowSuccess(ActiveRoomFollow rf) {
        var now = DateTime.UtcNow;
        Log.Warning($"[room follow] arrived at {rf.Hint.To.Kind} (terr={rf.Hint.To.Territory}, ward={rf.Hint.To.Ward}, room={rf.Hint.To.Room}, target={rf.Hint.ToTargetId}) - ready to resume link");
        if(RoomFollowHereTerritory() == null) hereAt = DateTime.MinValue;
        RegisterTravelRejoin(rf.LeaderUid, rf.LeaderIdent, rf.MyLink, rf.Hint.To, isLeader: false);
        TouchOnceConsent(rf.LeaderUid, now);
        roomFollow = null;
    }

    private unsafe bool MatchesExpectedYesno(ActiveRoomFollow rf, AddonSelectYesno* yesno, string prompt, TravelTexts texts) {
        if(prompt.Length == 0) return false;
        if(rf.AwaitingRoomConfirm)
            return (yesno->AtkUnitBase.ParentId != 0 && yesno->AtkUnitBase.ParentId == rf.LastMansionAddonId)
                || (texts.EnterYourRoomYesno.Length > 0 && string.Equals(prompt, texts.EnterYourRoomYesno, StringComparison.Ordinal))
                || MatchesTemplateLiterals(prompt, texts.EnterFcRoomLiterals)
                || MatchesTemplateLiterals(prompt, texts.EnterApartmentLiterals);
        if(rf.AwaitingWardConfirm)
            return (yesno->AtkUnitBase.ParentId != 0 && yesno->AtkUnitBase.ParentId == rf.LastPortalAddonId)
                || MatchesTemplateLiterals(prompt, texts.TravelToWardLiterals);
        if(texts.Yesno.TryGetValue(rf.Hint.To.Kind, out var exact) && exact.Contains(prompt)) return true;
        return rf.Hint.To.Kind switch {
            TravelDestKind.Ward => MatchesTemplateLiterals(prompt, texts.TravelToWardLiterals) || MatchesFreeWarpText(rf.Hint, prompt, question: true),
            TravelDestKind.WardExit or TravelDestKind.ZoneWarp => MatchesFreeWarpText(rf.Hint, prompt, question: true),
            _ => false,
        };
    }

    private unsafe bool AnyTravelDialogVisible() {
        foreach(var (name, _) in TravelAddons)
            if(GetReadyAddon<AtkUnitBase>(name) != null) return true;
        return false;
    }

    private static unsafe T* GetReadyAddon<T>(string name) where T : unmanaged {
        var addon = GameGui.GetAddonByName<T>(name, 1);
        if(addon == null) return null;
        var unit = (AtkUnitBase*)addon;
        return unit->IsVisible && unit->IsReady ? addon : null;
    }

    private static unsafe string ReadAtkValueString(AtkValue* values, ushort count, int index) {
        if(values == null || index < 0 || index >= count) return string.Empty;
        var val = values[index];
        var rawType = (AtkValueType)((int)val.Type & (int)AtkValueType.TypeMask);
        if(rawType is not (AtkValueType.String or AtkValueType.ConstString) || val.String.Value == null) return string.Empty;
        return MemoryHelper.ReadSeStringNullTerminated((nint)val.String.Value).TextValue;
    }

    private static unsafe bool AdvanceTalk(AddonTalk* talk) {
        var stage = AtkStage.Instance();
        if(stage == null) return false;
        var evt = new AtkEvent {
            Listener = (AtkEventListener*)talk,
            Target = &stage->AtkEventTarget,
            State = new AtkEventState { StateFlags = (AtkEventStateFlags)132 },
        };
        var data = new AtkEventData();
        talk->ReceiveEvent(AtkEventType.MouseDown, 0, &evt, &data);
        talk->ReceiveEvent(AtkEventType.MouseClick, 0, &evt, &data);
        talk->ReceiveEvent(AtkEventType.MouseUp, 0, &evt, &data);
        return true;
    }

    private static unsafe void FireCallback(AtkUnitBase* addon, bool close, int arg0) {
        var vals = stackalloc AtkValue[1];
        vals[0].Type = AtkValueType.Int; vals[0].Int = arg0;
        addon->FireCallback(1, vals, close);
    }

    private static unsafe void FireCallback(AtkUnitBase* addon, bool close, int arg0, int arg1) {
        var vals = stackalloc AtkValue[2];
        vals[0].Type = AtkValueType.Int; vals[0].Int = arg0;
        vals[1].Type = AtkValueType.Int; vals[1].Int = arg1;
        addon->FireCallback(2, vals, close);
    }

    private unsafe void CloseOpenDoorDialogs() {
        foreach(var (name, cancelArg) in TravelAddons)
            if(GetReadyAddon<AtkUnitBase>(name) is var unit && unit != null) FireCallback(unit, true, cancelArg);
    }

    private void CancelRoomFollow(string why, bool clearRejoin, string? userNote = null) {
        if(roomFollow is { } rf) {
            if(rf.WeInteracted) CloseOpenDoorDialogs();
            if(clearRejoin) doorRejoins.RemoveAll(r => r.PartnerUid == rf.LeaderUid);
            roomFollow = null;
            walkTarget = null;
            walkFacing = float.NaN;
            Log.Warning($"[room follow] cancelled: {why}");
            if(!string.IsNullOrEmpty(userNote)) Say(userNote);
        } else if(clearRejoin && doorRejoins.Count > 0) {
            doorRejoins.Clear();
        }
    }

    private void ResetRoomFollow() {
        CancelRoomFollow("reset", clearRejoin: true);
        lastNearAnchor = null; pendingLeaderTravel = null; activeLeaderHint = null;
        leaderWasBetweenAreas = false; travelHoldHereActive = false;
        recentLeaders.Clear(); roomFollowSeq.Clear(); doorRejoins.Clear();
    }

    // ------------------------------------------------------------------ WalkWithPair steering hook

    private unsafe bool UpdateRoomFollowWalk() {
        if(Objects.LocalPlayer is not { } self || walkHook == null || DoorFollowUnsafeNow() || BetweenAreas) return false;

        if(roomFollow is { } rf) {
            if(!rf.ShouldWalk) return false;
            walkTarget = rf.WalkGoal;
            walkTargetWalking = false;
            walkFacing = float.NaN;
            MatchWalkToggle(false);
            StuckJump(false);
            return true;
        }

        // On arrival in the destination zone/division, walk up to the leader so the link resumes
        // (covers both spawn offsets and Subdivision shard -> Subdivision entrance / apartment distance).
        if(config.FollowThroughDoors && doorRejoins.Count > 0) {
            var loc = CurrentTravelPlace();
            foreach(var r in doorRejoins) {
                if(r.IsLeader || !MatchesPlaceDestination(loc, r.Destination) || userMovedAt > r.CreatedAt.AddSeconds(0.2)) continue;
                if(r.PartnerIdent.Length == 0 || !byIdent.TryGetValue(r.PartnerIdent, out var leaderAddr) || !ObjectAlive(leaderAddr)) continue;
                if(LeaderReallyAt(leaderAddr) is not { } leaderPos) continue;
                var dist = FlatDistance(self.Position, leaderPos);
                if(dist > RejoinStopDistance(r.Link.Kind) && dist <= 45f && MathF.Abs(self.Position.Y - leaderPos.Y) <= 15f) {
                    walkTarget = leaderPos;
                    walkTargetWalking = dist < 2.5f;
                    walkFacing = float.NaN;
                    if(dist >= 2.5f) MatchWalkToggle(false);
                    StuckJump(false);
                    return true;
                }
            }
        }
        return false;
    }

    // ------------------------------------------------------------------ Cross-zone auto-resume (leader + follower)

    private sealed class TravelRejoin {
        public string PartnerUid = string.Empty;
        public string PartnerIdent = string.Empty;
        public TravelLinkInfo Link = null!;
        public TravelPlace Destination;
        public bool IsLeader;
        public DateTime CreatedAt;
    }

    private const double DoorRejoinTtlSeconds = 30.0;
    private readonly List<TravelRejoin> doorRejoins = new();

    private void RegisterTravelRejoin(string partnerUid, string partnerIdent, TravelLinkInfo link, TravelPlace destination, bool isLeader) {
        doorRejoins.RemoveAll(r => r.PartnerUid == partnerUid);
        doorRejoins.Add(new TravelRejoin {
            PartnerUid = partnerUid, PartnerIdent = partnerIdent, Link = link, Destination = destination, IsLeader = isLeader, CreatedAt = DateTime.UtcNow,
        });
    }

    /// <summary>True while an active cross-zone rejoin exists for this pair, so DropRemote and consent ticks preserve Accept-Once consents.</summary>
    private bool RoomFollowKeepsConsent(string uid) {
        var now = DateTime.UtcNow;
        foreach(var r in doorRejoins)
            if(r.PartnerUid == uid && (now - r.CreatedAt).TotalSeconds <= DoorRejoinTtlSeconds) return true;
        return false;
    }

    private unsafe void RetakeDoorLinks() {
        if(doorRejoins.Count == 0 || Objects.LocalPlayer is not { } self || BetweenAreas || !config.Enabled || DoorFollowUnsafeNow()) return;
        var now = DateTime.UtcNow;
        var loc = CurrentTravelPlace();

        for(var i = doorRejoins.Count - 1; i >= 0; i--) {
            var r = doorRejoins[i];
            if((now - r.CreatedAt).TotalSeconds > DoorRejoinTtlSeconds || SenderAccess(r.PartnerUid) == PairAccess.None) {
                doorRejoins.RemoveAt(i);
                continue;
            }
            if(!MatchesPlaceDestination(loc, r.Destination)) continue;
            if(!r.IsLeader) TouchOnceConsent(r.PartnerUid, now);

            if(r.PartnerIdent.Length == 0 || !byIdent.TryGetValue(r.PartnerIdent, out var partnerReal) || !ObjectAlive(partnerReal)) continue;
            // Wait until both sides report the destination zone in "here" so DropRemote has already run (prevents Carry drops).
            if(r.IsLeader && RoomFollowHereTerritory() != null) continue;
            if(!syncPeers.TryGetValue(r.PartnerUid, out var peer) || peer.Zone != $"{self.CurrentWorld.RowId}:{loc.Territory}") continue;
            if(RemoteFor(partnerReal) is not { Owner: not 0 } remote) continue;
            // Always use true server position and verify proximity before checking DoorLinkAlreadyActive (same-zone warps).
            if(LeaderReallyAt(partnerReal) is not { } theirPos) continue;
            var dist = FlatDistance(self.Position, theirPos);
            if(dist > 4.5f) continue;

            if(DoorLinkAlreadyActive(r, self.Address, partnerReal, remote)) {
                if(!r.IsLeader) TouchOnceConsent(r.PartnerUid, now);
                doorRejoins.RemoveAt(i);
                continue;
            }

            if(!r.IsLeader) {
                if(r.Link.Kind is TravelLinkKind.Hand or TravelLinkKind.BothHands && !r.Link.LeaderHeld && dist <= 2.2f
                   && TryResumeHands(partnerReal, theirPos, r.Link.Kind == TravelLinkKind.BothHands, r.Link.PartnerSide, r.Link.LeaderSide)) {
                    retookAt = now;
                    TouchOnceConsent(r.PartnerUid, now);
                    doorRejoins.RemoveAt(i);
                    Log.Warning("[room follow] follower resumed hand-hold after zone transition");
                }
                continue;
            }

            var resumed = r.Link.Kind switch {
                TravelLinkKind.Hand or TravelLinkKind.BothHands =>
                    dist <= 2.4f && (r.Link.LeaderHeld || (now - r.CreatedAt).TotalSeconds > 1.5)
                    && TryResumeHands(partnerReal, theirPos, r.Link.Kind == TravelLinkKind.BothHands, r.Link.LeaderSide, r.Link.PartnerSide),
                TravelLinkKind.Leash => dist <= 4.5f && TryResumeLeash(partnerReal, r.Link),
                TravelLinkKind.Carry => dist <= 2.5f && TryResumeCarry(partnerReal, r.PartnerIdent, r.Link, remote),
                TravelLinkKind.TailDrag => dist <= 2.4f && TryResumeTailDrag(partnerReal, r.Link, remote),
                _ => false,
            };
            if(resumed) {
                retookAt = now;
                doorRejoins.RemoveAt(i);
                Log.Warning($"[room follow] leader resumed {r.Link.Kind} with {NameOf(partnerReal)} after zone transition");
            }
        }
    }

    private bool DoorLinkAlreadyActive(TravelRejoin r, nint selfAddr, nint partnerReal, RemotePlayer remote) => r.Link.Kind switch {
        TravelLinkKind.Hand or TravelLinkKind.BothHands => IHoldHandOf(partnerReal) || HoldsMyHandOnly(remote, selfAddr),
        TravelLinkKind.Leash => r.IsLeader ? LeashLineOf(partnerReal) != null : LeashedBy(remote.Owner),
        TravelLinkKind.Carry => r.IsLeader ? CarryOf(partnerReal) is { On: true } : CarriesMe(remote),
        TravelLinkKind.TailDrag => r.IsLeader ? tailDrag != null && tailDrag.Real == partnerReal : DragsMyTail(remote, selfAddr),
        _ => true,
    };

    private bool TryResumeHands(nint partnerReal, Vector3 theirPos, bool bothHands, int mySide, int theirSide) {
        if(bothHands) {
            if((hands[0] is { Releasing: false } h0 && h0.Actor != partnerReal) || (hands[1] is { Releasing: false } h1 && h1.Actor != partnerReal)) return false;
            CreateResumedHand(0, partnerReal, ZoneDef.HandZone(1), theirPos);
            CreateResumedHand(1, partnerReal, ZoneDef.HandZone(0), theirPos);
            return true;
        }
        var side = Math.Clamp(mySide, 0, 1);
        if(hands[side] is { Releasing: false } busy && busy.Actor != partnerReal) return false;
        CreateResumedHand(side, partnerReal, ZoneDef.HandZone(Math.Clamp(theirSide, 0, 1)), theirPos);
        return true;
    }

    private void CreateResumedHand(int side, nint actor, int zone, Vector3 theirPos) {
        var hold = new HandHold {
            Side = side, Actor = actor, Zone = zone, HasTarget = true, Size = 1,
            SurfaceWorld = theirPos + Vector3.UnitY, OutwardWorld = Vector3.UnitZ, UpWorld = Vector3.UnitY,
        };
        hands[side] = hold;
        StartGrip(hold, hold.SurfaceWorld);
    }

    private bool TryResumeLeash(nint partnerReal, TravelLinkInfo link) {
        if(LeashLineOf(partnerReal) != null) return true;
        var balloon = (link.LeashFlags & LeashOptions.Balloon) != 0;
        if(!balloon && (DrawnLalafell(partnerReal) || SelfLalafell)) return false;
        var side = Math.Clamp(link.LeaderSide, 0, 1);
        var added = new LeashLine {
            Actor = partnerReal, Side = side, Slot = -1,
            Skin = link.Skin.Length > 0 ? link.Skin : PickedLook(),
            Balloon = balloon,
            CuffFront = (link.LeashFlags & LeashOptions.CuffFront) != 0,
            Crotch = (link.LeashFlags & LeashOptions.Crotch) != 0,
            Length = Math.Clamp(link.Length, 0.3f, 1f),
        };
        if(balloon) {
            added.Skin = BalloonCord(added.Skin);
            balloonMoves.Enqueue((partnerReal, partnerReal));
            balloonGone.TryRemove(partnerReal, out _);
        }
        // Release only the leash side and any hand holding partnerReal so another partner's hand stays held.
        if(hands[side] is { Releasing: false } busy) busy.Releasing = true;
        for(var s = 0; s < 2; s++) if(hands[s] is { Releasing: false } h && h.Actor == partnerReal) h.Releasing = true;
        leashLines.Add(added);
        RenumberLeashes();
        leashCarry = leashCarryBalloon = false;
        return true;
    }

    private bool TryResumeCarry(nint partnerReal, string partnerIdent, TravelLinkInfo link, RemotePlayer remote) {
        if(CarryOf(partnerReal) != null || carries.Count >= CarryMost || tailDrag != null) return false;
        var one = CarryStart(partnerReal, partnerIdent, Math.Clamp(link.LeaderSide, 0, CarryMost - 1));
        if(link.CarryKind >= 0 && link.CarryKind < CarryData.Poses.Length && CarryKindOk(link.CarryKind, Objects.LocalPlayer?.Address ?? 0, partnerReal))
            one.Kind = link.CarryKind;
        if(remote.Carry.Accepts.Contains(MyIdent())) { one.WasOn = true; one.On = true; }
        return true;
    }

    private bool TryResumeTailDrag(nint partnerReal, TravelLinkInfo link, RemotePlayer remote) {
        if(tailDrag != null || carries.Count > 0 || TailZone < 0 || Objects.LocalPlayer is not { } self) return false;
        var side = Math.Clamp(link.LeaderSide, 0, 1);
        if(hands[side] is { Releasing: false }) return false;
        var along = Math.Clamp(link.Along, 0f, 1f);
        if(!TailDragReaches(self.Address, side, partnerReal, along, out var at)) return false;
        var hold = new HandHold {
            Side = side, Actor = partnerReal, Zone = TailZone, SurfaceWorld = at, HasTarget = true, Size = 1,
            OutwardWorld = Vector3.UnitZ, UpWorld = Vector3.UnitY, Weight = hands[side]?.Weight ?? 0, TailDrag = true,
        };
        if(TargetFor(partnerReal, TailZone, out var t)) {
            hold.OutwardWorld = Vector3.Normalize(Vector3.Transform(t.Outward, t.RootRotation));
            hold.UpWorld = Vector3.Normalize(Vector3.Transform(t.BodyUp, t.RootRotation));
            hold.Size = t.Size;
        }
        if(hands[side] is { } before) LetPartGo(before);
        hands[side] = hold;
        StartGrip(hold, at);
        hold.GripT = hold.StartT = along;
        LooseGripFromPose(hold);
        tailDrag = new TailDragOne {
            Hold = hold, Real = partnerReal, Name = NameOf(partnerReal), Along = along,
            Pair = true, WasOn = remote.Carry.Accepts.Contains(MyIdent()), AskedAt = clock.Elapsed.TotalSeconds,
        };
        return true;
    }
}
