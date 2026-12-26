using System;
using System.Collections.Generic;
using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GrabbySlappy;

// Pure, offline-testable protocol, validation, destination classification, and room/dialog math for RoomFollow.
// Wire JSON keeps compact field keys ("dr", "q", "ft", "fh", "fr", "d", "p", "tt", "th", "tr", "k", "ak", "fw", "tw", "ti", "lk")
// so hints stay well under the sync relay's 8 KB payload limit and remain backwards-compatible with existing peers.
internal static class RoomFollowCore {
    internal const uint DoorApartmentBuildingEntrance = 2007402;
    internal const uint PortalGateAnchorId = 1;
    internal const int HousingMaxWards = 30;
    internal const int MansionRoomsPerSection = 15;
    internal const int MansionMaxRoomNumber = 512;
    internal const int MaxLinksPerHint = 6;
    internal const int MaxRoomSeq = 1_000_000_000;

    private const uint EventHandlerCategoryWarp = 2;
    private const uint MinEObjBaseId = 2_000_000;
    private const uint MinENpcBaseId = 1_000_000;
    private const uint MaxAetheryteRowId = 100_000;
    private const uint MansionAccessVacant = 1;
    private const uint MansionAccessUnlockedBit = 2;

    // Verified housing door EventObj DataIds (estate, FC chambers, workshop, apartment doors).
    private static readonly HashSet<uint> WhitelistedDoors = new() {
        2002737, 2002738,                                           // Estate entrance / exit
        2004353, 2004624, 2004625, 2004626, 2008126, 2011571,       // FC chambers entrances
        2004361, 2005124,                                           // FC chambers exit / workshop exit
        DoorApartmentBuildingEntrance, 2007403, 2007404, 2007444,   // Apartment entrance / lobby / rooms / room exit
    };

    // Territory groups kept explicit because TerritoryIntendedUse == 14 covers all indoor housing indiscriminately,
    // and early fade-in resolution needs PrivateRoomTerritories to wait until HousingManager.GetCurrentRoom() > 0.
    private static readonly HashSet<uint> ApartmentLobbyTerritories = new() { 573, 574, 575, 654, 985 };
    private static readonly HashSet<uint> PrivateRoomTerritories = new() { 384, 385, 386, 652, 983, 608, 609, 610, 655, 999 };
    private static readonly HashSet<uint> WorkshopTerritories = new() { 423, 424, 425, 653, 984 };
    private static readonly HashSet<uint> ResidentialWardTerritories = new() { 339, 340, 341, 641, 979 };

    // Verified residential district entrance (AgentHousingPortal) and ferry/exit (Warp) NPC BaseIds.
    private static readonly HashSet<uint> WhitelistedWardNpcs = new() {
        1000868, 1001263, 1005655, 1005656, 1007994, 1007995, 1007999, 1008000, 1019006, 1031682, 1036049,
    };

    internal enum AnchorKind {
        Door = 0,
        HousingAethernet = 1,
        CityAetheryte = 2,
        WardEntranceNpc = 3,
        WardPortalGate = 4,   // Walk-through residential district blue zone line (AgentHousingPortal)
        ExitRange = 5,        // Walk-through city/field zone line (ExitRangeLayoutInstance)
        WarpObject = 6,       // Free Lumina Warp-backed EventObj (non-housing doors/ferries)
        WarpNpc = 7,          // Free Lumina Warp-backed EventNpc (exit/ferry NPCs)
    }

    internal enum TravelDestKind {
        Unknown = 0,
        EstateInterior = 1,
        Exterior = 2,
        ApartmentLobby = 3,
        PrivateRoom = 4,
        Workshop = 5,
        Ward = 6,
        HousingAethernet = 7,
        CityAethernet = 8,
        WardExit = 9,
        ZoneLine = 10,
        ZoneWarp = 11,
    }

    internal enum TravelLinkKind {
        None = 0,
        Hand = 1,
        BothHands = 2,
        Leash = 3,
        Carry = 4,
        TailDrag = 5,
    }

    [Flags]
    internal enum LeashOptions {
        None = 0,
        Balloon = 1,
        CuffFront = 2,
        Crotch = 4,
    }

    internal readonly record struct TravelPlace(
        uint Territory,
        ulong HouseId,
        int Ward,
        int Room,
        TravelDestKind Kind,
        bool IsOutside = false);

    internal sealed class TravelLinkInfo {
        public string To = string.Empty;
        public TravelLinkKind Kind;
        public int LeaderSide;
        public int PartnerSide;
        public int CarryKind;
        public LeashOptions LeashFlags;
        public bool LeaderHeld = true;
        public string Skin = string.Empty;
        public float Length = 1f;
        public float Along = 0.6f;

        internal int WireDetail => Kind switch {
            TravelLinkKind.Hand or TravelLinkKind.BothHands => PartnerSide,
            TravelLinkKind.Carry => CarryKind,
            TravelLinkKind.Leash => (int)LeashFlags,
            _ => 0,
        };
    }

    internal sealed class TravelHint {
        public int Seq;
        public AnchorKind AnchorKind = AnchorKind.Door;
        public TravelPlace From;
        public TravelPlace To;
        public uint AnchorId;
        public Vector3 AnchorPos;
        public uint ToTargetId;
        public List<TravelLinkInfo> Links = new();
    }

    internal static bool IsWhitelistedDoor(uint dataId) => WhitelistedDoors.Contains(dataId);
    internal static bool IsWhitelistedWardNpc(uint dataId) => WhitelistedWardNpcs.Contains(dataId);
    internal static bool IsResidentialWardTerritory(uint territoryId) => ResidentialWardTerritories.Contains(territoryId);
    internal static bool IsApartmentLobbyTerritory(uint territoryId) => ApartmentLobbyTerritories.Contains(territoryId);
    internal static bool IsWalkThroughAnchor(AnchorKind kind) => kind is AnchorKind.WardPortalGate or AnchorKind.ExitRange;
    internal static bool IsWarpRowId(uint rowId) => (rowId >> 16) == EventHandlerCategoryWarp;
    internal static float RejoinStopDistance(TravelLinkKind kind) => kind == TravelLinkKind.TailDrag ? 0.55f : 1.3f;

    /// <summary>Exclude the upstream leader UID so chained followers (A -> B -> C) never echo back to A.</summary>
    internal static List<(string Uid, TravelLinkInfo Link)> FilterDownstreamLinks(
        List<(string Uid, TravelLinkInfo Link)> links, string? upstreamLeaderUid) {
        if(string.IsNullOrEmpty(upstreamLeaderUid) || links.Count == 0) return links;
        var filtered = new List<(string Uid, TravelLinkInfo Link)>(links.Count);
        foreach(var item in links)
            if(!string.Equals(item.Uid, upstreamLeaderUid, StringComparison.Ordinal)) filtered.Add(item);
        return filtered;
    }

    internal static bool MatchesPlaceDestination(TravelPlace cur, TravelPlace target) {
        if(cur.Territory != target.Territory) return false;
        return target.Kind switch {
            TravelDestKind.Exterior => cur.IsOutside && cur.Room == 0,
            TravelDestKind.Ward or TravelDestKind.HousingAethernet =>
                cur.IsOutside && cur.Room == 0 && (target.Ward < 0 || cur.Ward == target.Ward),
            TravelDestKind.CityAethernet or TravelDestKind.WardExit
                or TravelDestKind.ZoneLine or TravelDestKind.ZoneWarp => true,
            _ => cur.HouseId == target.HouseId && cur.Room == target.Room,
        };
    }

    internal static bool WardEntryMatchesOrigin(uint fromTerritory, uint toWardTerritory) => toWardTerritory switch {
        339 => fromTerritory is 128 or 129 or 135 or 339,
        340 => fromTerritory is 132 or 133 or 148 or 340,
        341 => fromTerritory is 130 or 131 or 140 or 341,
        641 => fromTerritory is 628 or 641,
        979 => fromTerritory is 418 or 419 or 886 or 979,
        _ => false,
    };

    internal static bool WardExitMatchesOrigin(uint fromWardTerritory, uint toTerritory) => fromWardTerritory switch {
        339 => toTerritory is 129 or 135,
        340 => toTerritory is 133 or 148,
        341 => toTerritory is 131 or 140,
        641 => toTerritory is 628,
        979 => toTerritory is 418 or 886,
        _ => false,
    };

    /// <summary>Match a HousingAethernet SelectString entry against PlaceName, stripping optional [tag] prefix and trailing period.</summary>
    internal static bool MatchesHousingAethernetEntry(string menuEntry, string placeName) {
        if(string.IsNullOrWhiteSpace(menuEntry) || string.IsNullOrWhiteSpace(placeName)) return false;
        var cleanPlace = placeName.Replace('\u00A0', ' ').Trim().TrimEnd('.', '。');
        if(cleanPlace.Length == 0) return false;
        var s = menuEntry.Replace('\u00A0', ' ').Trim();
        if(s.StartsWith('[') && s.IndexOf(']') is > 0 and var close) s = s[(close + 1)..].TrimStart();
        return string.Equals(s.TrimEnd('.', '。').Trim(), cleanPlace, StringComparison.Ordinal);
    }

    internal static TravelDestKind ClassifyDestination(uint territoryId, bool isInside, bool isOutside, bool isInWorkshop, int room) {
        if(isInWorkshop || WorkshopTerritories.Contains(territoryId)) return TravelDestKind.Workshop;
        if(PrivateRoomTerritories.Contains(territoryId)) return room > 0 ? TravelDestKind.PrivateRoom : TravelDestKind.Unknown;
        if(room > 0) return TravelDestKind.PrivateRoom;
        if(isInside) return IsApartmentLobbyTerritory(territoryId) ? TravelDestKind.ApartmentLobby : TravelDestKind.EstateInterior;
        return isOutside ? TravelDestKind.Exterior : TravelDestKind.Unknown;
    }

    internal static bool TryGetRoomTabAndSlot(int roomNumber, out int sectionTab, out int slotIndex) {
        if(roomNumber < 1 || roomNumber > MansionMaxRoomNumber) { sectionTab = slotIndex = -1; return false; }
        sectionTab = (roomNumber - 1) / MansionRoomsPerSection;
        slotIndex = (roomNumber - 1) % MansionRoomsPerSection;
        return true;
    }

    internal static bool IsRoomSlotEnterable(uint accessState, string ownerName, string localPlayerName) =>
        accessState != MansionAccessVacant && (
            (accessState & MansionAccessUnlockedBit) != 0
            || (ownerName.Length > 0 && localPlayerName.Length > 0 && string.Equals(ownerName, localPlayerName, StringComparison.Ordinal)));

    /// <summary>Extract literal text segments outside nested &lt;...&gt; Lumina macro tags.</summary>
    internal static string[] ExtractTemplateLiterals(string macroTemplate) {
        if(string.IsNullOrEmpty(macroTemplate)) return Array.Empty<string>();
        var parts = new List<string>();
        var sb = new StringBuilder();
        var depth = 0;
        foreach(var ch in macroTemplate) {
            if(ch == '<') {
                if(depth == 0 && sb.Length > 0) {
                    var piece = sb.ToString().Trim();
                    if(piece.Length > 0) parts.Add(piece);
                    sb.Clear();
                }
                depth++;
            } else if(ch == '>') {
                if(depth > 0) depth--;
            } else if(depth == 0) {
                sb.Append(ch == '\u00A0' ? ' ' : ch);
            }
        }
        if(sb.Length > 0 && sb.ToString().Trim() is { Length: > 0 } tail) parts.Add(tail);
        return parts.ToArray();
    }

    internal static bool MatchesTemplateLiterals(string promptText, string[] literals) {
        if(literals.Length == 0 || string.IsNullOrWhiteSpace(promptText)) return false;
        var normalized = promptText.Replace('\u00A0', ' ');
        var pos = 0;
        foreach(var lit in literals) {
            var idx = normalized.IndexOf(lit, pos, StringComparison.Ordinal);
            if(idx < 0) return false;
            pos = idx + lit.Length;
        }
        return true;
    }

    // ------------------------------------------------------------------ wire JSON ("dr" field)

    private static readonly JsonSerializerOptions WireJson = new() {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private sealed class WireLink {
        [JsonPropertyName("to")] public string? To { get; set; }
        [JsonPropertyName("k")] public int? Kind { get; set; }
        [JsonPropertyName("ms")] public int? LeaderSide { get; set; }
        [JsonPropertyName("ts")] public int? Detail { get; set; }
        [JsonPropertyName("lh")] public int? LeaderHeld { get; set; }
        [JsonPropertyName("sk")] public string? Skin { get; set; }
        [JsonPropertyName("ln")] public float? Length { get; set; }
        [JsonPropertyName("lo")] public float? Along { get; set; }
    }

    private sealed class WireHint {
        [JsonPropertyName("q")] public int? Seq { get; set; }
        [JsonPropertyName("ft")] public uint? FromTerr { get; set; }
        [JsonPropertyName("fh")] public ulong? FromHouse { get; set; }
        [JsonPropertyName("fr")] public int? FromRoom { get; set; }
        [JsonPropertyName("d")] public uint? AnchorId { get; set; }
        [JsonPropertyName("p")] public float[]? Pos { get; set; }
        [JsonPropertyName("tt")] public uint? ToTerr { get; set; }
        [JsonPropertyName("th")] public ulong? ToHouse { get; set; }
        [JsonPropertyName("tr")] public int? ToRoom { get; set; }
        [JsonPropertyName("k")] public int? Kind { get; set; }
        [JsonPropertyName("ak")] public int? AnchorKind { get; set; }
        [JsonPropertyName("fw")] public int? FromWard { get; set; }
        [JsonPropertyName("tw")] public int? ToWard { get; set; }
        [JsonPropertyName("ti")] public uint? ToTargetId { get; set; }
        [JsonPropertyName("lk")] public List<WireLink>? Links { get; set; }
    }

    private static float Round3(float v) => float.IsFinite(v) ? MathF.Round(v, 3) : 0f;

    private static string CleanToken(string? text, int maxLen) {
        if(string.IsNullOrEmpty(text)) return string.Empty;
        var sb = new StringBuilder(Math.Min(text.Length, maxLen));
        foreach(var ch in text) {
            if(sb.Length >= maxLen) break;
            if(char.IsAsciiLetterOrDigit(ch) || ch is '_' or '-' or ':') sb.Append(ch);
        }
        return sb.ToString();
    }

    private static bool IsValidAnchorForDest(AnchorKind anchorKind, uint dataId, TravelDestKind destKind) =>
        dataId != 0 && destKind switch {
            TravelDestKind.EstateInterior or TravelDestKind.Exterior or TravelDestKind.ApartmentLobby
                or TravelDestKind.PrivateRoom or TravelDestKind.Workshop =>
                anchorKind == AnchorKind.Door && IsWhitelistedDoor(dataId),
            TravelDestKind.Ward =>
                (anchorKind == AnchorKind.CityAetheryte && dataId < MaxAetheryteRowId)
                || (anchorKind == AnchorKind.WardEntranceNpc && IsWhitelistedWardNpc(dataId))
                || (anchorKind == AnchorKind.WardPortalGate && dataId == PortalGateAnchorId),
            TravelDestKind.WardExit =>
                (anchorKind == AnchorKind.WardPortalGate && dataId == PortalGateAnchorId)
                || (anchorKind == AnchorKind.WardEntranceNpc && IsWhitelistedWardNpc(dataId)),
            TravelDestKind.HousingAethernet => anchorKind == AnchorKind.HousingAethernet && dataId >= MinEObjBaseId,
            TravelDestKind.CityAethernet => anchorKind == AnchorKind.CityAetheryte && dataId < MaxAetheryteRowId,
            TravelDestKind.ZoneLine => anchorKind == AnchorKind.ExitRange,
            TravelDestKind.ZoneWarp =>
                (anchorKind == AnchorKind.WarpObject && dataId >= MinEObjBaseId)
                || (anchorKind == AnchorKind.WarpNpc && dataId >= MinENpcBaseId && dataId < MinEObjBaseId),
            _ => false,
        };

    private static bool IsValidHint(TravelHint h) {
        if(h.Seq <= 0 || h.Seq > MaxRoomSeq || h.Links.Count == 0) return false;
        if(h.To.Kind < TravelDestKind.EstateInterior || h.To.Kind > TravelDestKind.ZoneWarp) return false;
        if(!IsValidAnchorForDest(h.AnchorKind, h.AnchorId, h.To.Kind)) return false;
        if(!float.IsFinite(h.AnchorPos.X) || !float.IsFinite(h.AnchorPos.Y) || !float.IsFinite(h.AnchorPos.Z) || h.AnchorPos.Length() > 100000f) return false;
        if(h.From.Ward < -1 || h.From.Ward >= HousingMaxWards || h.To.Ward < -1 || h.To.Ward >= HousingMaxWards) return false;
        if(h.From.Room < 0 || h.From.Room > MansionMaxRoomNumber || h.To.Room < 0 || h.To.Room > MansionMaxRoomNumber) return false;
        if(h.To.Kind == TravelDestKind.PrivateRoom && h.To.Room <= 0) return false;
        if(h.To.Kind == TravelDestKind.Ward && (h.To.Ward < 0 || !IsResidentialWardTerritory(h.To.Territory) || !WardEntryMatchesOrigin(h.From.Territory, h.To.Territory))) return false;
        if(h.To.Kind == TravelDestKind.WardExit && !WardExitMatchesOrigin(h.From.Territory, h.To.Territory)) return false;
        if(h.To.Kind is TravelDestKind.HousingAethernet or TravelDestKind.CityAethernet && h.ToTargetId == 0) return false;
        if(h.To.Kind is TravelDestKind.ZoneLine or TravelDestKind.ZoneWarp && (h.From.Territory == 0 || h.To.Territory == 0 || h.From.Territory == h.To.Territory)) return false;
        if(h.To.Kind is not (TravelDestKind.HousingAethernet or TravelDestKind.CityAethernet)
           && !(h.To.Kind == TravelDestKind.Ward && h.ToTargetId != 0)
           && h.From.Territory == h.To.Territory && h.From.HouseId == h.To.HouseId && h.From.Ward == h.To.Ward && h.From.Room == h.To.Room) return false;
        return true;
    }

    internal static string SerializeTravelHintField(TravelHint hint) {
        if(!IsValidHint(hint)) return string.Empty;
        var links = new List<WireLink>(Math.Min(hint.Links.Count, MaxLinksPerHint));
        foreach(var link in hint.Links) {
            if(links.Count >= MaxLinksPerHint) break;
            var to = CleanToken(link.To, 32);
            if(to.Length == 0 || link.Kind == TravelLinkKind.None) continue;
            var skin = link.Kind == TravelLinkKind.Leash ? CleanToken(link.Skin, 40) : string.Empty;
            links.Add(new WireLink {
                To = to,
                Kind = (int)link.Kind,
                LeaderSide = link.LeaderSide,
                Detail = link.WireDetail,
                LeaderHeld = link.LeaderHeld ? null : 0,
                Skin = skin.Length > 0 ? skin : null,
                Length = link.Kind == TravelLinkKind.Leash && link.Length < 0.995f ? Round3(Math.Clamp(link.Length, 0.3f, 1f)) : null,
                Along = link.Kind == TravelLinkKind.TailDrag ? Round3(Math.Clamp(link.Along, 0f, 1f)) : null,
            });
        }
        if(links.Count == 0) return string.Empty;
        var wire = new WireHint {
            Seq = hint.Seq,
            FromTerr = hint.From.Territory,
            FromHouse = hint.From.HouseId,
            FromRoom = hint.From.Room,
            AnchorId = hint.AnchorId,
            Pos = new[] { Round3(hint.AnchorPos.X), Round3(hint.AnchorPos.Y), Round3(hint.AnchorPos.Z) },
            ToTerr = hint.To.Territory,
            ToHouse = hint.To.HouseId,
            ToRoom = hint.To.Room,
            Kind = (int)hint.To.Kind,
            AnchorKind = hint.AnchorKind != AnchorKind.Door ? (int)hint.AnchorKind : null,
            FromWard = hint.From.Ward >= 0 ? hint.From.Ward : null,
            ToWard = hint.To.Ward >= 0 ? hint.To.Ward : null,
            ToTargetId = hint.ToTargetId > 0 ? hint.ToTargetId : null,
            Links = links,
        };
        return ",\"dr\":" + JsonSerializer.Serialize(wire, WireJson);
    }

    internal static bool TryParseTravelHint(JsonElement dr, out TravelHint hint) {
        hint = null!;
        if(dr.ValueKind != JsonValueKind.Object) return false;
        WireHint? w;
        try { w = dr.Deserialize<WireHint>(WireJson); } catch(JsonException) { return false; }
        if(w is not { Seq: { } seq, FromTerr: { } ft, FromHouse: { } fh, FromRoom: { } fr, AnchorId: { } anchorId,
            Pos: { Length: 3 } posArr, ToTerr: { } tt, ToHouse: { } th, ToRoom: { } tr, Kind: { } kInt, Links: { Count: > 0 } wireLinks })
            return false;
        var akInt = w.AnchorKind ?? (int)AnchorKind.Door;
        if(akInt < (int)AnchorKind.Door || akInt > (int)AnchorKind.WarpNpc) return false;
        if(kInt < (int)TravelDestKind.EstateInterior || kInt > (int)TravelDestKind.ZoneWarp) return false;

        var links = new List<TravelLinkInfo>(Math.Min(wireLinks.Count, MaxLinksPerHint));
        foreach(var item in wireLinks) {
            if(links.Count >= MaxLinksPerHint) break;
            if(item is not { To: { Length: > 0 and <= 32 } to, Kind: { } lkInt }) continue;
            if(lkInt < (int)TravelLinkKind.Hand || lkInt > (int)TravelLinkKind.TailDrag) continue;
            var lkKind = (TravelLinkKind)lkInt;
            var ts = Math.Clamp(item.Detail ?? 0, 0, 64);
            links.Add(new TravelLinkInfo {
                To = to,
                Kind = lkKind,
                LeaderSide = Math.Clamp(item.LeaderSide ?? 0, 0, 3),
                PartnerSide = lkKind is TravelLinkKind.Hand or TravelLinkKind.BothHands ? Math.Clamp(ts, 0, 1) : 0,
                CarryKind = lkKind == TravelLinkKind.Carry ? ts : 0,
                LeashFlags = lkKind == TravelLinkKind.Leash ? (LeashOptions)(ts & 7) : LeashOptions.None,
                LeaderHeld = (item.LeaderHeld ?? 1) != 0,
                Skin = CleanToken(item.Skin, 40),
                Length = item.Length is { } lnv && float.IsFinite(lnv) ? Math.Clamp(lnv, 0.3f, 1f) : 1f,
                Along = item.Along is { } lov && float.IsFinite(lov) ? Math.Clamp(lov, 0f, 1f) : 0.6f,
            });
        }

        var candidate = new TravelHint {
            Seq = seq,
            AnchorKind = (AnchorKind)akInt,
            From = new TravelPlace(ft, fh, w.FromWard ?? -1, fr, TravelDestKind.Unknown),
            To = new TravelPlace(tt, th, w.ToWard ?? -1, tr, (TravelDestKind)kInt),
            AnchorId = anchorId,
            AnchorPos = new Vector3(posArr[0], posArr[1], posArr[2]),
            ToTargetId = w.ToTargetId ?? 0u,
            Links = links,
        };
        if(!IsValidHint(candidate)) return false;
        hint = candidate;
        return true;
    }

    internal sealed class SeqDeduplicator {
        private readonly Dictionary<string, int> lastSeen = new(StringComparer.Ordinal);
        public bool TryAccept(string senderUid, int seq) => TryAccept(senderUid, seq, out _);
        public bool TryAccept(string senderUid, int seq, out int previous) {
            previous = 0;
            if(string.IsNullOrEmpty(senderUid) || seq <= 0) return false;
            if(lastSeen.TryGetValue(senderUid, out previous) && seq <= previous) return false;
            if(lastSeen.Count > 256) lastSeen.Clear();
            lastSeen[senderUid] = seq;
            return true;
        }
        public void Forget(string senderUid) => lastSeen.Remove(senderUid);
        public void Clear() => lastSeen.Clear();
    }

    public static uint? ResolveHereTerritoryOverride(
        bool hasPending, uint pendingFromTerritory, double pendingAgeSeconds, double pendingTimeoutSeconds,
        bool hasActiveHint, uint activeHintFromTerritory, bool withinHereHoldWindow) =>
        hasPending && pendingAgeSeconds >= 0 && pendingAgeSeconds < pendingTimeoutSeconds ? pendingFromTerritory
        : hasActiveHint && withinHereHoldWindow ? activeHintFromTerritory
        : null;
}
