using System;
using System.Collections.Generic;
using System.Numerics;
using System.Text.Json;

namespace GrabbySlappy.Tests;

// Offline checks for RoomFollowCore (source/RoomFollowCore.cs): JSON round-trip, seq deduplication,
// MansionSelectRoom tab/slot indexing, AccessState rules, localized template matching, whitelist/anchor checks,
// general ExitRange/Warp transitions, chained-follower link filtering, and rejoin helpers.
internal static class Program {
    private static int failed;

    private static void Check(string what, bool ok) {
        Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {what}");
        if(!ok) failed++;
    }

    private static void CheckEq<T>(string what, T saw, T expected) {
        var ok = EqualityComparer<T>.Default.Equals(saw, expected);
        Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {what}: {saw}{(ok ? "" : $", not {expected}")}");
        if(!ok) failed++;
    }

    private static bool ParseWrapped(string drField, out RoomFollowCore.TravelHint hint) {
        hint = null!;
        if(string.IsNullOrEmpty(drField)) return false;
        using var doc = JsonDocument.Parse("{\"v\":1,\"h\":[]" + drField + "}");
        return doc.RootElement.TryGetProperty("dr", out var dr) && RoomFollowCore.TryParseTravelHint(dr, out hint);
    }

    private static bool ParseDrObject(string drObjectJson, out RoomFollowCore.TravelHint hint) {
        using var doc = JsonDocument.Parse(drObjectJson);
        return RoomFollowCore.TryParseTravelHint(doc.RootElement, out hint);
    }

    private static int Main() {
        // 1. MansionSelectRoom page/slot index math
        var roomCases = new (int Room, bool Valid, int Tab, int Slot)[] {
            (0, false, -1, -1),
            (-5, false, -1, -1),
            (1, true, 0, 0),
            (15, true, 0, 14),
            (16, true, 1, 0),
            (30, true, 1, 14),
            (31, true, 2, 0),
            (90, true, 5, 14),
            (512, true, 34, 1),
            (513, false, -1, -1),
        };
        foreach(var (room, valid, tab, slot) in roomCases) {
            var ok = RoomFollowCore.TryGetRoomTabAndSlot(room, out var gotTab, out var gotSlot);
            Check($"room {room} valid={valid} -> tab {tab} slot {slot} (got valid={ok} tab={gotTab} slot={gotSlot})",
                ok == valid && gotTab == tab && gotSlot == slot);
        }

        // 2. MansionSelectRoom AccessState unlocked / locked / vacant / owner checks
        Check("access 2 (unlocked) enterable by guest", RoomFollowCore.IsRoomSlotEnterable(2, "Leader Name", "Guest Name"));
        Check("access 6 (unlocked + greeting flag) enterable by guest", RoomFollowCore.IsRoomSlotEnterable(6, "Leader Name", "Guest Name"));
        Check("access 0 (locked) blocked for guest", !RoomFollowCore.IsRoomSlotEnterable(0, "Leader Name", "Guest Name"));
        Check("access 4 (locked + greeting flag) blocked for guest", !RoomFollowCore.IsRoomSlotEnterable(4, "Leader Name", "Guest Name"));
        Check("access 1 (vacant) blocked for everyone", !RoomFollowCore.IsRoomSlotEnterable(1, "", "Guest Name"));
        Check("access 0 (locked) enterable by own owner", RoomFollowCore.IsRoomSlotEnterable(0, "My Name", "My Name"));

        // 3. Housing door whitelist checks (accept all 14 verified doors, reject non-doors)
        uint[] validDoors = {
            2002737, 2002738,
            2004353, 2004624, 2004625, 2004626, 2008126, 2011571,
            2004361, 2005124,
            2007402, 2007403, 2007404, 2007444,
        };
        foreach(var id in validDoors)
            Check($"whitelist accepts door {id}", RoomFollowCore.IsWhitelistedDoor(id));

        uint[] nonDoors = { 0, 1, 2002736 /* placard */, 2005236 /* fabrication station */, 2006999 /* orchestrion */, 2007405, 9999999 };
        foreach(var id in nonDoors)
            Check($"whitelist rejects non-door {id}", !RoomFollowCore.IsWhitelistedDoor(id));

        // 4. "dr" JSON serialization & deserialization round-trip (multi-link, compact, typed link fields)
        var original = new RoomFollowCore.TravelHint {
            Seq = 7,
            From = new RoomFollowCore.TravelPlace(339, 9876543210UL, -1, 0, RoomFollowCore.TravelDestKind.Exterior),
            To = new RoomFollowCore.TravelPlace(608, 9876543210UL, -1, 42, RoomFollowCore.TravelDestKind.PrivateRoom),
            AnchorId = RoomFollowCore.DoorApartmentBuildingEntrance,
            AnchorPos = new Vector3(12.345f, -4.5f, 67.89f),
            Links = new List<RoomFollowCore.TravelLinkInfo> {
                new() { To = "ABCDEF0123456789ABCDEF01", Kind = RoomFollowCore.TravelLinkKind.Hand, LeaderSide = 1, PartnerSide = 0, LeaderHeld = false },
                new() { To = "11223344556677889900AABB", Kind = RoomFollowCore.TravelLinkKind.Leash, LeaderSide = 0, LeashFlags = RoomFollowCore.LeashOptions.Balloon | RoomFollowCore.LeashOptions.CuffFront, Skin = "steel", Length = 0.75f },
                new() { To = "FFEEDDCCBBAA998877665544", Kind = RoomFollowCore.TravelLinkKind.Carry, LeaderSide = 2, CarryKind = 4 },
                new() { To = "0102030405060708090A0B0C", Kind = RoomFollowCore.TravelLinkKind.TailDrag, LeaderSide = 1, Along = 0.65f },
            },
        };
        var field = RoomFollowCore.SerializeTravelHintField(original);
        Check($"serialized 'dr' field non-empty and compact ({field.Length} chars)", field.Length > 0 && field.Length < 450);
        Check("serialized 'dr' round-trips cleanly", ParseWrapped(field, out var parsed));
        if(parsed != null) {
            CheckEq("round-trip seq", parsed.Seq, original.Seq);
            CheckEq("round-trip fromTerritory", parsed.From.Territory, original.From.Territory);
            CheckEq("round-trip fromHouseId", parsed.From.HouseId, original.From.HouseId);
            CheckEq("round-trip fromRoom", parsed.From.Room, original.From.Room);
            CheckEq("round-trip anchorId", parsed.AnchorId, original.AnchorId);
            Check("round-trip anchorPos", Vector3.Distance(parsed.AnchorPos, original.AnchorPos) < 0.01f);
            CheckEq("round-trip toTerritory", parsed.To.Territory, original.To.Territory);
            CheckEq("round-trip toHouseId", parsed.To.HouseId, original.To.HouseId);
            CheckEq("round-trip toRoom", parsed.To.Room, original.To.Room);
            CheckEq("round-trip toKind", parsed.To.Kind, original.To.Kind);
            CheckEq("round-trip link count", parsed.Links.Count, 4);
            CheckEq("round-trip link[0] LeaderHeld", parsed.Links[0].LeaderHeld, false);
            CheckEq("round-trip link[0] PartnerSide", parsed.Links[0].PartnerSide, 0);
            CheckEq("round-trip link[1] LeashFlags", parsed.Links[1].LeashFlags, RoomFollowCore.LeashOptions.Balloon | RoomFollowCore.LeashOptions.CuffFront);
            CheckEq("round-trip link[1] Skin", parsed.Links[1].Skin, "steel");
            Check("round-trip link[1] Length", MathF.Abs(parsed.Links[1].Length - 0.75f) < 0.01f);
            CheckEq("round-trip link[2] CarryKind", parsed.Links[2].CarryKind, 4);
            Check("round-trip link[3] TailDrag along", MathF.Abs(parsed.Links[3].Along - 0.65f) < 0.01f);
        }

        // 5. Reject forged / non-whitelisted / malformed "dr" payloads
        Check("parser rejects non-whitelisted door DataId (placard 2002736)",
            !ParseDrObject("{\"q\":1,\"ft\":339,\"fh\":1,\"fr\":0,\"d\":2002736,\"p\":[1,2,3],\"tt\":282,\"th\":1,\"tr\":0,\"k\":1,\"lk\":[{\"to\":\"AABB\",\"k\":1,\"ms\":0,\"ts\":1}]}", out _));
        Check("parser rejects PrivateRoom destination with room 0",
            !ParseDrObject("{\"q\":1,\"ft\":339,\"fh\":1,\"fr\":0,\"d\":2007402,\"p\":[1,2,3],\"tt\":608,\"th\":1,\"tr\":0,\"k\":4,\"lk\":[{\"to\":\"AABB\",\"k\":1,\"ms\":0,\"ts\":1}]}", out _));
        Check("parser rejects unchanged destination",
            !ParseDrObject("{\"q\":1,\"ft\":282,\"fh\":5,\"fr\":0,\"d\":2002737,\"p\":[1,2,3],\"tt\":282,\"th\":5,\"tr\":0,\"k\":1,\"lk\":[{\"to\":\"AABB\",\"k\":1,\"ms\":0,\"ts\":1}]}", out _));
        Check("parser rejects empty link list",
            !ParseDrObject("{\"q\":1,\"ft\":339,\"fh\":1,\"fr\":0,\"d\":2002737,\"p\":[1,2,3],\"tt\":282,\"th\":1,\"tr\":0,\"k\":1,\"lk\":[]}", out _));

        // 6. Sequence deduplication
        var dedup = new RoomFollowCore.SeqDeduplicator();
        Check("seq 1 accepted first time", dedup.TryAccept("ABCDE23456", 1));
        Check("seq 1 rejected duplicate", !dedup.TryAccept("ABCDE23456", 1));
        Check("seq 0 rejected", !dedup.TryAccept("ABCDE23456", 0));
        Check("seq 2 accepted", dedup.TryAccept("ABCDE23456", 2));
        Check("seq 1 rejected stale", !dedup.TryAccept("ABCDE23456", 1));
        Check("seq 1 accepted for different sender", dedup.TryAccept("ZYXWV98765", 1));
        dedup.Forget("ABCDE23456");
        Check("seq 1 accepted after Forget", dedup.TryAccept("ABCDE23456", 1));

        // 7. Localized template literal matching (EN / JA / DE / FR from Lumina Addon[6461] & Addon[6784])
        var enLits = RoomFollowCore.ExtractTemplateLiterals("Enter <if([gstr1==gstr3],your,<if(gnum8,<ennoun(ObjStr,2,gnum8,1,1)>,gstr3)>'s)> room?");
        Check("EN template matches guest room prompt", RoomFollowCore.MatchesTemplateLiterals("Enter Jane Doe's room?", enLits));
        Check("EN template rejects unrelated prompt", !RoomFollowCore.MatchesTemplateLiterals("Relinquish all rights to this property?", enLits));

        var jaLits = RoomFollowCore.ExtractTemplateLiterals("<num(lnum1)>号室：<if(gnum8,<sheet(ObjStr,gnum8,0)>,gstr3)>の個室に移動します。 <br>よろしいですか？");
        Check("JA template matches FC room prompt", RoomFollowCore.MatchesTemplateLiterals("001号室：Jane Doeの個室に移動します。\nよろしいですか？", jaLits));

        var deLits = RoomFollowCore.ExtractTemplateLiterals("Wohnung Nr. <num(lnum1)> von <if([gstr1==gstr3],dir,gstr3)> betreten?");
        Check("DE template matches apartment prompt", RoomFollowCore.MatchesTemplateLiterals("Wohnung Nr. 15 von Jane Doe betreten?", deLits));

        var frLits = RoomFollowCore.ExtractTemplateLiterals("Aller dans la chambre n°<num(lnum1)> (<if(gnum8,<sheet(ObjStr,gnum8,0)>,gstr3)>)<nbsp>?");
        Check("FR template matches FC room prompt", RoomFollowCore.MatchesTemplateLiterals("Aller dans la chambre n°15 (Jane Doe)\u00A0?", frLits));

        // 8. Destination classification
        CheckEq("classify workshop", RoomFollowCore.ClassifyDestination(423, true, false, true, 0), RoomFollowCore.TravelDestKind.Workshop);
        CheckEq("classify FC private room", RoomFollowCore.ClassifyDestination(384, true, false, false, 12), RoomFollowCore.TravelDestKind.PrivateRoom);
        CheckEq("classify apartment room", RoomFollowCore.ClassifyDestination(608, true, false, false, 45), RoomFollowCore.TravelDestKind.PrivateRoom);
        CheckEq("classify apartment room waits when room=0 during load", RoomFollowCore.ClassifyDestination(609, true, false, false, 0), RoomFollowCore.TravelDestKind.Unknown);
        CheckEq("classify FC chamber waits when room=0 during load", RoomFollowCore.ClassifyDestination(385, true, false, false, 0), RoomFollowCore.TravelDestKind.Unknown);
        CheckEq("classify Empyreum workshop by territory", RoomFollowCore.ClassifyDestination(984, true, false, false, 0), RoomFollowCore.TravelDestKind.Workshop);
        CheckEq("classify apartment lobby", RoomFollowCore.ClassifyDestination(573, true, false, false, 0), RoomFollowCore.TravelDestKind.ApartmentLobby);
        CheckEq("classify estate interior", RoomFollowCore.ClassifyDestination(282, true, false, false, 0), RoomFollowCore.TravelDestKind.EstateInterior);
        CheckEq("classify exterior", RoomFollowCore.ClassifyDestination(339, false, true, false, 0), RoomFollowCore.TravelDestKind.Exterior);
        CheckEq("classify non-housing", RoomFollowCore.ClassifyDestination(129, false, false, false, 0), RoomFollowCore.TravelDestKind.Unknown);

        // 9. Origin territory override for "here" during zoning / initial hint flush
        Check("here override none in normal play", RoomFollowCore.ResolveHereTerritoryOverride(false, 0, 0, 35, false, 0, false) == null);
        CheckEq("here override keeps origin while pending", RoomFollowCore.ResolveHereTerritoryOverride(true, 574, 4.0, 35, false, 0, false), (uint?)574);
        Check("here override clears when pending times out", RoomFollowCore.ResolveHereTerritoryOverride(true, 574, 36.0, 35, false, 0, false) == null);
        CheckEq("here override keeps origin during initial hint hold", RoomFollowCore.ResolveHereTerritoryOverride(false, 0, 0, 35, true, 574, true), (uint?)574);
        Check("here override clears after initial hint hold expires", RoomFollowCore.ResolveHereTerritoryOverride(false, 0, 0, 35, true, 574, false) == null);

        // 10. Ward entry & Aethernet round-trip, validation, and HousingAethernet entry matching
        var oneHandLink = new List<RoomFollowCore.TravelLinkInfo> {
            new() { To = "AA11BB22CC33", Kind = RoomFollowCore.TravelLinkKind.Hand, LeaderSide = 0, PartnerSide = 1 },
        };

        var wardHint = new RoomFollowCore.TravelHint {
            Seq = 11,
            AnchorKind = RoomFollowCore.AnchorKind.CityAetheryte,
            From = new RoomFollowCore.TravelPlace(132, 0, -1, 0, RoomFollowCore.TravelDestKind.Unknown),
            To = new RoomFollowCore.TravelPlace(340, 0, 11, 0, RoomFollowCore.TravelDestKind.Ward, IsOutside: true),
            AnchorId = 2,
            AnchorPos = new Vector3(31.5f, 1.2f, 34.0f),
            Links = oneHandLink,
        };
        var wardJson = RoomFollowCore.SerializeTravelHintField(wardHint);
        Check($"ward hint serialized ({wardJson.Length} chars)", wardJson.StartsWith(",\"dr\":{", StringComparison.Ordinal) && wardJson.Length < 400);
        Check("ward hint parses cleanly", ParseWrapped(wardJson, out var wp));
        CheckEq("ward AnchorKind", wp.AnchorKind, RoomFollowCore.AnchorKind.CityAetheryte);
        CheckEq("ward ToWard", wp.To.Ward, 11);
        CheckEq("ward ToKind", wp.To.Kind, RoomFollowCore.TravelDestKind.Ward);

        var haHint = new RoomFollowCore.TravelHint {
            Seq = 12,
            AnchorKind = RoomFollowCore.AnchorKind.HousingAethernet,
            From = new RoomFollowCore.TravelPlace(340, 0, 11, 0, RoomFollowCore.TravelDestKind.Exterior, IsOutside: true),
            To = new RoomFollowCore.TravelPlace(340, 0, 11, 0, RoomFollowCore.TravelDestKind.HousingAethernet, IsOutside: true),
            AnchorId = 2007434,
            AnchorPos = new Vector3(-50f, 10f, 20f),
            ToTargetId = 1966112,
            Links = oneHandLink,
        };
        var haJson = RoomFollowCore.SerializeTravelHintField(haHint);
        Check($"housing aethernet hint serialized ({haJson.Length} chars)", haJson.Length > 0 && haJson.Length < 400);
        Check("housing aethernet hint parses cleanly", ParseWrapped(haJson, out var hap));
        CheckEq("ha AnchorKind", hap.AnchorKind, RoomFollowCore.AnchorKind.HousingAethernet);
        CheckEq("ha FromWard", hap.From.Ward, 11);
        CheckEq("ha ToTargetId", hap.ToTargetId, 1966112u);

        var cityAeHint = new RoomFollowCore.TravelHint {
            Seq = 13,
            AnchorKind = RoomFollowCore.AnchorKind.CityAetheryte,
            From = new RoomFollowCore.TravelPlace(132, 0, -1, 0, RoomFollowCore.TravelDestKind.Unknown),
            To = new RoomFollowCore.TravelPlace(133, 0, -1, 0, RoomFollowCore.TravelDestKind.CityAethernet),
            AnchorId = 2,
            AnchorPos = new Vector3(31.5f, 1.2f, 34.0f),
            ToTargetId = 28,
            Links = oneHandLink,
        };
        var cityJson = RoomFollowCore.SerializeTravelHintField(cityAeHint);
        Check("city aethernet hint parses cleanly", ParseWrapped(cityJson, out var cp));
        CheckEq("city ToTargetId", cp.ToTargetId, 28u);
        CheckEq("city ToKind", cp.To.Kind, RoomFollowCore.TravelDestKind.CityAethernet);

        // Cross-city mismatch (e.g., Gridania 132 -> Mist 339 paid estate teleport) must be rejected.
        Check("parser rejects cross-city ward entry (132 -> 339)",
            !ParseDrObject("{\"q\":14,\"ft\":132,\"fh\":0,\"fr\":0,\"d\":2,\"p\":[0,0,0],\"tt\":339,\"th\":0,\"tr\":0,\"k\":6,\"ak\":2,\"tw\":4,\"lk\":[{\"to\":\"A1\",\"k\":1,\"ms\":0,\"ts\":1}]}", out _));
        Check("parser rejects non-whitelisted ward NPC",
            !ParseDrObject("{\"q\":15,\"ft\":132,\"fh\":0,\"fr\":0,\"d\":9999999,\"p\":[0,0,0],\"tt\":340,\"th\":0,\"tr\":0,\"k\":6,\"ak\":3,\"tw\":4,\"lk\":[{\"to\":\"A1\",\"k\":1,\"ms\":0,\"ts\":1}]}", out _));
        Check("parser rejects out-of-range ward 30",
            !ParseDrObject("{\"q\":16,\"ft\":132,\"fh\":0,\"fr\":0,\"d\":2,\"p\":[0,0,0],\"tt\":340,\"th\":0,\"tr\":0,\"k\":6,\"ak\":2,\"tw\":30,\"lk\":[{\"to\":\"A1\",\"k\":1,\"ms\":0,\"ts\":1}]}", out _));

        Check("HousingAethernet matches plain entry", RoomFollowCore.MatchesHousingAethernetEntry("Dappled Stalls.", "Dappled Stalls"));
        Check("HousingAethernet matches tagged entry", RoomFollowCore.MatchesHousingAethernetEntry("[Residential District] Dappled Stalls.", "Dappled Stalls"));
        Check("HousingAethernet does not confuse Main with Subdivision", !RoomFollowCore.MatchesHousingAethernetEntry("[Subdivision] Dappled Stalls Subdivision.", "Dappled Stalls"));
        Check("HousingAethernet matches Subdivision entry", RoomFollowCore.MatchesHousingAethernetEntry("[Subdivision] Lily Hills Subdivision.", "Lily Hills Subdivision"));
        Check("HousingAethernet matches JA entry", RoomFollowCore.MatchesHousingAethernetEntry("[拡張街] リリーヒルズ拡張街", "リリーヒルズ拡張街"));

        // 11. Walk-through residential gate zone line (ward switch & ward exit)
        var gateWardSwitch = new RoomFollowCore.TravelHint {
            Seq = 17,
            AnchorKind = RoomFollowCore.AnchorKind.WardPortalGate,
            From = new RoomFollowCore.TravelPlace(339, 0, 0, 0, RoomFollowCore.TravelDestKind.Exterior, IsOutside: true),
            To = new RoomFollowCore.TravelPlace(339, 0, 5, 0, RoomFollowCore.TravelDestKind.Ward, IsOutside: true),
            AnchorId = RoomFollowCore.PortalGateAnchorId,
            AnchorPos = new Vector3(12f, 2f, -34f),
            Links = oneHandLink,
        };
        var gateSwitchJson = RoomFollowCore.SerializeTravelHintField(gateWardSwitch);
        Check($"gate ward switch serialized ({gateSwitchJson.Length} chars)", gateSwitchJson.Length > 0);
        Check("gate ward switch parses cleanly", ParseWrapped(gateSwitchJson, out var gsp));
        CheckEq("gate ward switch AnchorKind", gsp.AnchorKind, RoomFollowCore.AnchorKind.WardPortalGate);
        CheckEq("gate ward switch ToWard", gsp.To.Ward, 5);

        var gateExit = new RoomFollowCore.TravelHint {
            Seq = 18,
            AnchorKind = RoomFollowCore.AnchorKind.WardPortalGate,
            From = new RoomFollowCore.TravelPlace(339, 0, 0, 0, RoomFollowCore.TravelDestKind.Exterior, IsOutside: true),
            To = new RoomFollowCore.TravelPlace(135, 0, -1, 0, RoomFollowCore.TravelDestKind.WardExit),
            AnchorId = RoomFollowCore.PortalGateAnchorId,
            AnchorPos = new Vector3(12f, 2f, -34f),
            Links = oneHandLink,
        };
        var gateExitJson = RoomFollowCore.SerializeTravelHintField(gateExit);
        Check("gate ward exit parses cleanly", ParseWrapped(gateExitJson, out var gep));
        CheckEq("gate ward exit ToKind", gep.To.Kind, RoomFollowCore.TravelDestKind.WardExit);
        Check("parser rejects same-ward switch (ward 0 -> ward 0)",
            !ParseDrObject("{\"q\":19,\"ft\":339,\"fh\":0,\"fw\":0,\"fr\":0,\"d\":1,\"p\":[0,0,0],\"tt\":339,\"th\":0,\"tw\":0,\"tr\":0,\"k\":6,\"ak\":4,\"lk\":[{\"to\":\"A1\",\"k\":1,\"ms\":0,\"ts\":1}]}", out _));
        Check("parser accepts same-ward subdivision jump when ToTargetId is set",
            ParseDrObject("{\"q\":19,\"ft\":340,\"fh\":0,\"fw\":16,\"fr\":0,\"d\":1005655,\"p\":[0,0,0],\"tt\":340,\"th\":0,\"tw\":16,\"tr\":0,\"k\":6,\"ak\":3,\"ti\":1966111,\"lk\":[{\"to\":\"A1\",\"k\":1,\"ms\":0,\"ts\":1}]}", out var subWard)
            && subWard.ToTargetId == 1966111u);
        Check("parser rejects mismatched ward exit (Mist 339 -> Central Shroud 148)",
            !ParseDrObject("{\"q\":20,\"ft\":339,\"fh\":0,\"fw\":0,\"fr\":0,\"d\":1,\"p\":[0,0,0],\"tt\":148,\"th\":0,\"tr\":0,\"k\":9,\"ak\":4,\"lk\":[{\"to\":\"A1\",\"k\":1,\"ms\":0,\"ts\":1}]}", out _));

        // 12. General walk-through zone lines (ExitRange) and free Lumina Warp objects/NPCs (ZoneWarp)
        var zoneLineHint = new RoomFollowCore.TravelHint {
            Seq = 21,
            AnchorKind = RoomFollowCore.AnchorKind.ExitRange,
            From = new RoomFollowCore.TravelPlace(132, 0, -1, 0, RoomFollowCore.TravelDestKind.Unknown),
            To = new RoomFollowCore.TravelPlace(133, 0, -1, 0, RoomFollowCore.TravelDestKind.ZoneLine),
            AnchorId = 4123456,
            AnchorPos = new Vector3(-10.5f, 4.2f, 88.1f),
            Links = oneHandLink,
        };
        var zoneLineJson = RoomFollowCore.SerializeTravelHintField(zoneLineHint);
        Check("ExitRange zone line round-trips cleanly", ParseWrapped(zoneLineJson, out var zlp));
        CheckEq("ExitRange AnchorKind", zlp.AnchorKind, RoomFollowCore.AnchorKind.ExitRange);
        CheckEq("ExitRange ToKind", zlp.To.Kind, RoomFollowCore.TravelDestKind.ZoneLine);
        CheckEq("ExitRange AnchorId", zlp.AnchorId, 4123456u);

        Check("parser rejects same-territory ExitRange",
            !ParseDrObject("{\"q\":22,\"ft\":132,\"fh\":0,\"fr\":0,\"d\":4123456,\"p\":[0,0,0],\"tt\":132,\"th\":0,\"tr\":0,\"k\":10,\"ak\":5,\"lk\":[{\"to\":\"A1\",\"k\":1,\"ms\":0,\"ts\":1}]}", out _));
        Check("parser rejects ExitRange paired with Ward destination",
            !ParseDrObject("{\"q\":23,\"ft\":132,\"fh\":0,\"fr\":0,\"d\":4123456,\"p\":[0,0,0],\"tt\":340,\"th\":0,\"tw\":1,\"tr\":0,\"k\":6,\"ak\":5,\"lk\":[{\"to\":\"A1\",\"k\":1,\"ms\":0,\"ts\":1}]}", out _));

        var warpObjHint = new RoomFollowCore.TravelHint {
            Seq = 24,
            AnchorKind = RoomFollowCore.AnchorKind.WarpObject,
            From = new RoomFollowCore.TravelPlace(129, 0, -1, 0, RoomFollowCore.TravelDestKind.Unknown),
            To = new RoomFollowCore.TravelPlace(128, 0, -1, 0, RoomFollowCore.TravelDestKind.ZoneWarp),
            AnchorId = 2001234,
            AnchorPos = new Vector3(1f, 2f, 3f),
            Links = oneHandLink,
        };
        var warpObjJson = RoomFollowCore.SerializeTravelHintField(warpObjHint);
        Check("WarpObject ZoneWarp round-trips cleanly", ParseWrapped(warpObjJson, out var wop));
        CheckEq("WarpObject AnchorKind", wop.AnchorKind, RoomFollowCore.AnchorKind.WarpObject);
        CheckEq("WarpObject ToKind", wop.To.Kind, RoomFollowCore.TravelDestKind.ZoneWarp);

        var warpNpcHint = new RoomFollowCore.TravelHint {
            Seq = 25,
            AnchorKind = RoomFollowCore.AnchorKind.WarpNpc,
            From = new RoomFollowCore.TravelPlace(129, 0, -1, 0, RoomFollowCore.TravelDestKind.Unknown),
            To = new RoomFollowCore.TravelPlace(135, 0, -1, 0, RoomFollowCore.TravelDestKind.ZoneWarp),
            AnchorId = 1002345,
            AnchorPos = new Vector3(4f, 5f, 6f),
            Links = oneHandLink,
        };
        var warpNpcJson = RoomFollowCore.SerializeTravelHintField(warpNpcHint);
        Check("WarpNpc ZoneWarp round-trips cleanly", ParseWrapped(warpNpcJson, out var wnp));
        CheckEq("WarpNpc AnchorKind", wnp.AnchorKind, RoomFollowCore.AnchorKind.WarpNpc);
        CheckEq("WarpNpc ToKind", wnp.To.Kind, RoomFollowCore.TravelDestKind.ZoneWarp);

        Check("parser rejects WarpObject with non-EObj ID (< 2000000)",
            !ParseDrObject("{\"q\":26,\"ft\":129,\"fh\":0,\"fr\":0,\"d\":1002345,\"p\":[0,0,0],\"tt\":128,\"th\":0,\"tr\":0,\"k\":11,\"ak\":6,\"lk\":[{\"to\":\"A1\",\"k\":1,\"ms\":0,\"ts\":1}]}", out _));
        Check("parser rejects WarpNpc with EObj ID (>= 2000000)",
            !ParseDrObject("{\"q\":27,\"ft\":129,\"fh\":0,\"fr\":0,\"d\":2001234,\"p\":[0,0,0],\"tt\":135,\"th\":0,\"tr\":0,\"k\":11,\"ak\":7,\"lk\":[{\"to\":\"A1\",\"k\":1,\"ms\":0,\"ts\":1}]}", out _));
        Check("IsWarpRowId accepts Warp category (0x20000..0x2FFFF)", RoomFollowCore.IsWarpRowId(131148) && RoomFollowCore.IsWarpRowId(131160));
        Check("IsWarpRowId rejects CustomTalk and HousingAethernet rows", !RoomFollowCore.IsWarpRowId(721074) && !RoomFollowCore.IsWarpRowId(1966081));

        // 13. Chained follower link filtering (A -> B -> C never echoes back to A)
        var chainLinks = new List<(string Uid, RoomFollowCore.TravelLinkInfo Link)> {
            ("LEADER_A", new RoomFollowCore.TravelLinkInfo { To = "IDENT_A", Kind = RoomFollowCore.TravelLinkKind.Hand }),
            ("FOLLOWER_C", new RoomFollowCore.TravelLinkInfo { To = "IDENT_C", Kind = RoomFollowCore.TravelLinkKind.Carry }),
        };
        var downstream = RoomFollowCore.FilterDownstreamLinks(chainLinks, "LEADER_A");
        CheckEq("chained follower keeps only downstream C", downstream.Count, 1);
        CheckEq("chained follower kept UID is C", downstream[0].Uid, "FOLLOWER_C");
        var soloFollower = new List<(string Uid, RoomFollowCore.TravelLinkInfo Link)> {
            ("LEADER_A", new RoomFollowCore.TravelLinkInfo { To = "IDENT_A", Kind = RoomFollowCore.TravelLinkKind.Hand }),
        };
        CheckEq("2-person follower excludes upstream leader (no echo)", RoomFollowCore.FilterDownstreamLinks(soloFollower, "LEADER_A").Count, 0);

        // 14. Rejoin stop distance & place destination matching
        Check("tail drag walks closer than hand-hold for arm reach",
            RoomFollowCore.RejoinStopDistance(RoomFollowCore.TravelLinkKind.TailDrag) < RoomFollowCore.RejoinStopDistance(RoomFollowCore.TravelLinkKind.Hand));
        Check("MatchesPlaceDestination matches ZoneLine by territory",
            RoomFollowCore.MatchesPlaceDestination(
                new RoomFollowCore.TravelPlace(133, 0, -1, 0, RoomFollowCore.TravelDestKind.Unknown),
                new RoomFollowCore.TravelPlace(133, 0, -1, 0, RoomFollowCore.TravelDestKind.ZoneLine)));
        Check("MatchesPlaceDestination rejects wrong territory for ZoneWarp",
            !RoomFollowCore.MatchesPlaceDestination(
                new RoomFollowCore.TravelPlace(132, 0, -1, 0, RoomFollowCore.TravelDestKind.Unknown),
                new RoomFollowCore.TravelPlace(133, 0, -1, 0, RoomFollowCore.TravelDestKind.ZoneWarp)));

        Console.WriteLine(failed == 0 ? "all right" : $"{failed} wrong");
        return failed == 0 ? 0 : 1;
    }
}
