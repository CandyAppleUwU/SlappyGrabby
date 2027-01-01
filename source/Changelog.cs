using System;

namespace GrabbySlappy;

/// <summary>Player-facing changes grouped by published build, newest first.</summary>
internal static class Changelog {
    // The identifiers follow GitHub logins. Edit just the values to change player-facing names.
    private const string AdysonLN = "Adyson";
    private const string CalandraH = "Calandra";
    private const string CandyAppleUwU = "Candy";
    private const string FirstMelody = "FirstMelody";
    private const string Nyotee = "Nyaughty";
    private const string Zurazan = "Zurazan";
    private const string arandommug = "arandommug";
    private const string fakegoober = "fakegoober";
    private const string ginqueerjay = "ginqueerjay";
    private const string link0402 = "Luci";
    private const string noidontwantowork = "noidontwantowork";
    private const string thranos785 = "thranos785";
    private const string whatmekota = "whatmekota";
    private const string wozaiha = "wozaiha";

    internal enum Kind { New, Improved, Fixed }

    internal readonly record struct Note(Kind Category, string Text, bool Adult, string[] Credits) {
        internal bool Matches(bool showAdult, string search, string? contributor) {
            if(Adult && !showAdult) return false;
            if(contributor != null && !Credits.AsSpan().Contains(contributor)) return false;
            if(Text.Contains(search, StringComparison.OrdinalIgnoreCase)) return true;
            foreach(var tag in Credits)
                if(tag.Contains(search, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }
    }

    internal sealed record Release(string Version, params Note[] Notes) {
        internal string Title { get; } = "Version " + Version;
    }

    private static string[] Tags(string? by, string? also) =>
        by == null ? [] : also == null ? ["@" + by] : ["@" + by, "@" + also];

    private static Note New(string text, string? by = null, string? also = null, bool adult = false) => new(Kind.New, text, adult, Tags(by, also));
    private static Note Improved(string text, string? by = null, string? also = null, bool adult = false) => new(Kind.Improved, text, adult, Tags(by, also));
    private static Note Fixed(string text, string? by = null, string? also = null, bool adult = false) => new(Kind.Fixed, text, adult, Tags(by, also));

    // One entry per public download (latest.zip). Testing builds roll into the next release.
    internal static Release[] Releases { get; } = [
        new("0.2.93",
            New("Choose a pool difficulty from the gear menu on the table.", CandyAppleUwU), // e6df2f69, 5e3e9bdf
            New("Stand on sun loungers, hot tub rims and sauna benches, or sit on a raised prop floor.", CandyAppleUwU), // 19d3da6f, e6df2f69, 0ecaae58
            Improved("Move closer to a card table or board and use the same poses you use on other seats.", CandyAppleUwU), // 21f2b3f9, 45805fe9
            Improved("The camera follows you up onto props, and other characters look up to meet your eyes.", CandyAppleUwU), // 97f0e09f, d60a8401
            Fixed("Pool cues now face the right way, and the gear button opens the table settings.", CandyAppleUwU)), // 0ecaae58
        new("0.2.83",
            New("Drag hands and feet during a carry. You can also reposition held hands and the hand holding a leash.", CandyAppleUwU), // d59cabda
            New("Set your depth in a hot tub from the Pose menu and add lights or a float.", CandyAppleUwU), // 290f7140, 5f6ebcbe
            New("Assign a key to interact with props only while you hold it.", CandyAppleUwU), // c9b3a5ad
            New("Choose whether fluid marks stay on your character when you change zones.", CalandraH, adult: true), // PR #156
            Improved("Fold the Props, Faces, Signs and Minigames windows down to their title bars.", CandyAppleUwU), // 99daadd0
            Improved("Carried characters swing their legs more smoothly when you run.", CandyAppleUwU), // c169e16b
            Fixed("Floats stay apart, and you stay on yours as it drifts.", CandyAppleUwU), // 701598dc
            Fixed("Fluid marks on a pair stay where they landed.", CalandraH, adult: true)), // PR #155
        new("0.2.56",
            Improved("Drag the controls for seats, pools and rides to a new spot. They remember where you put them.", CandyAppleUwU), // 5b061bcc
            Improved("Slide smoothly between seats while hands resting on you follow along.", CandyAppleUwU), // e5f51a63
            Fixed("Emotes on props continue after a character redraw.", CandyAppleUwU), // 34005dc3
            Fixed("A pair who picks up another item after a throw no longer keeps throwing.", CandyAppleUwU)), // 09a0aab7
        new("0.2.49",
            New("Swim or float in a pool, relax in a sauna or jacuzzi, or gather around a campfire or dinner table.", CandyAppleUwU), // 45d6d86a
            New("Play full emotes and dances while seated. Other players can see them too.", CandyAppleUwU), // abfae495
            New("With permission, a hand resting on a pair's throat can now squeeze.", whatmekota, adult: true), // PR #139
            Improved("Resize props up to twice their original size.", CandyAppleUwU), // 13e5cf22
            Improved("Unbind modifier keys in Settings.", Nyotee), // PR #144
            Improved("Fill levels are tracked separately. Tap or hold Push Out to control the amount.", wozaiha, adult: true), // PR #148
            Fixed("Searchable dropdowns keep their width when you open them.", Nyotee), // PR #142
            Fixed("Manual climax effects remain visible during animation playback.", link0402, adult: true)), // PR #150
        new("0.2.36",
            New("Added 40 party props, including rides, seats, cooking equipment and serving trays.", CandyAppleUwU), // bc9032f7
            New("Follow the person leading you through doors, across zones and via aethernet shards.", thranos785, CandyAppleUwU), // PR #118, rewritten in cda02d74
            New("Adjust the resting bend with a slider under Keep Customize+ spacing.", ginqueerjay, adult: true), // PR #131
            Improved("Place games on furniture and walls. Prop models now download separately from the plugin.", CandyAppleUwU), // 6cd38d53, ad8d306c
            Improved("Minigame controls and hints follow your keyboard layout.", AdysonLN), // PR #128
            Fixed("STOP ALL now ends incoming kisses too.", link0402), // PR #132
            Fixed("The hanging drip stays on the marked tip when Customize+ changes its scale or angle.", ginqueerjay, adult: true), // PR #130
            Fixed("Aiming a prop a second time no longer makes pairs see repeated throws.", CandyAppleUwU)), // 45d5462c
        new("0.2.25",
            Improved("Watch the cue and balls move in real time from within four metres of a pool table.", CandyAppleUwU), // ad6c1726
            Fixed("Other players holding hands no longer change your camera auto-adjustment setting.", CandyAppleUwU)), // 1294f14d
        new("0.2.24",
            New("Set the pace of card games and take breaks between hands.", AdysonLN), // PR #123
            New("Play for dares without putting down gil.", CandyAppleUwU), // 9e37751b
            Improved("Resize card tables, roulette wheels and boards up to twice their original size.", CandyAppleUwU), // 0fa0945f
            Improved("Each table keeps its own balances, even when you play with the same person twice.", CandyAppleUwU), // 07ee8911
            Fixed("Pool games resume after a break, and hands stay still at the roulette table.", CandyAppleUwU), // 9e37751b, ba9f1c50
            Fixed("Switching to a cutscene from first person restores your head.", CandyAppleUwU)), // 9ef25137
        new("0.2.13",
            Improved("Starting a race gives everyone ten seconds to join without a ready check.", CandyAppleUwU), // 540229aa
            Improved("A character's new sync code takes over automatically once the old code goes quiet.", CandyAppleUwU)), // aadf0761
        new("0.2.12",
            New("Play pool, poker, blackjack, roulette, chess and checkers, or race karts with up to eight players.", CandyAppleUwU), // 625a481f, 1489a279
            New("Set up fireworks, launch them and light them again.", CandyAppleUwU), // 69b27b81
            New("Hide 18+ options in Settings, including on the Quick Bar.", arandommug, link0402), // PR #103, rebuilt in d706c32e and 10d01d8c
            New("Export a support log from Diagnostics for the last three sessions with player names hidden.", Nyotee, link0402), // PR #115, aa62b094
            New("You can fight or leash your own actors.", fakegoober, link0402), // PR #62, aa43b20e and 4daedb1b
            New("Turn on Keep Customize+ spacing to stop bones bunching up in a soft pose.", ginqueerjay, link0402, adult: true), // PR #95, 4fb04444
            Improved("Slap with both hands at once. An early click waits until that hand is free.", Nyotee, link0402), // PR #114, 0773371d
            Improved("Hands rest on the outside of clothing, and grab previews take less work to draw.", link0402), // PR #121
            Fixed("Resting a hand on a kneeling character no longer lifts them off the floor.", CalandraH), // PR #111, 18e2bb60
            Fixed("Fluid lands where it should on bodies adjusted with Customize+.", CalandraH, link0402, adult: true), // PR #110, a25f3c49
            Fixed("Releasing a mouse grab no longer interrupts a hand used for DPS.", Nyotee, link0402, adult: true), // PR #116, hand handling in 441286c6
            Fixed("Loading screens no longer cause errors when a game board or card table disappears.", CandyAppleUwU)), // 6db557b5
        new("0.1.1933",
            Improved("Drunk and high effects now change how game sounds play by default.", CandyAppleUwU), // 243c8749
            Fixed("A drawing error no longer turns text into icons.", CandyAppleUwU)), // a31a6590
        new("0.1.1931",
            New("Aim throws with the mouse, break glasses and hand props to a targeted pair.", CandyAppleUwU), // 35935cd3, a0debe2e
            New("Shoot hoops, play volleyball or throw darts at a board.", CandyAppleUwU), // 1af603c3
            New("Show a status above your name or use your stats as an Honorific title.", AdysonLN), // PR #109
            Improved("Consent requests appear one at a time, and declining a request keeps it declined.", CandyAppleUwU), // 3658da66
            Fixed("Props stay above the floor, and hand previews follow the mouse on Customize+ bodies.", CandyAppleUwU)), // d74783fc, 89d195fc
        new("0.1.1885",
            Improved("Your expression changes when you use a prop, even during another animation.", CandyAppleUwU), // 4f497841
            Improved("Resting hands on objects takes less work each frame.", CandyAppleUwU, AdysonLN)), // 10ef1392
        new("0.1.1880",
            Improved("Changing a drink's colour updates the glass in your hand without replacing it.", CandyAppleUwU), // ec0f5bb9
            Fixed("Smoke, pours and hand previews stay behind the game interface.", CandyAppleUwU)), // e52846ad
        new("0.1.1874",
            New("Put favourite actions on the Quick Bar for one-click access.", AdysonLN), // PR #102
            New("Mix café drinks, pour beer and tilt a glass to take a sip.", CandyAppleUwU), // 3cf45304, 12818114
            New("Rest hands on tables or walls and drag your feet, hips and elbows into place.", CandyAppleUwU), // ee97b923, f09c9b37
            New("Sync animations with Plappy and check plugin dependencies in Settings.", link0402), // PR #101
            Improved("Each player can have up to 40 props.", CandyAppleUwU), // ec74a67b
            Improved("Pairs can see tail and hair grabs.", Nyotee), // PR #98
            Fixed("An empty cup no longer interrupts sync.", CandyAppleUwU)), // a5358ee2
        new("0.1.1824",
            New("Adjust where a cigarette sits on your lips and how much smoke a vape or joint makes.", CandyAppleUwU), // 4bcc6814
            Improved("The reversed grip pinches the prop between thumb and index finger.", CandyAppleUwU), // 81ae6db7
            Fixed("Pairs now see the first action you perform with a prop.", CandyAppleUwU)), // f0691f02
        new("0.1.1819",
            New("Hold and use RP props with different grips, sounds, flames, smoke and drinks.", CandyAppleUwU), // 31e23483, 6371eb3e
            New("Position your hands and elbows in the Toys window.", CandyAppleUwU, adult: true), // e509054a
            Improved("Drag an elbow directly to change the bend in your arm.", CandyAppleUwU), // cf8a33ee
            Improved("STOP ALL clears active props and poses.", CandyAppleUwU)), // 8eda4650
        new("0.1.1775",
            New("Preview where your hand will land before grabbing.", fakegoober), // PR #88
            New("Choose people on the phone and save facial poses.", CandyAppleUwU), // b76c763d
            New("The Toybox fits your grip to the width of the toy.", CandyAppleUwU, adult: true), // b76c763d
            Improved("Requests show who is asking, and a code change for a known contact asks for confirmation.", CandyAppleUwU), // 9f1fd45b
            Fixed("Pairs on older versions can see toys moved by remote again.", CandyAppleUwU, adult: true)), // 18705e96
        new("0.1.1746",
            Improved("Strokers use their full range of motion and respond to mouth, chest and hand contact.", link0402, adult: true)), // PR #92
        new("0.1.1745",
            Improved("The phone, selfie stick and camera follow crouches, kisses and kneeling.", CandyAppleUwU), // 0bba866d
            Improved("Adjust alignment during DPS regardless of who started it.", CandyAppleUwU, adult: true), // cc27ead0
            Fixed("Selfies preserve rolled-back eyes when the expression calls for them.", CandyAppleUwU)), // 239f3a46
        new("0.1.1740",
            Fixed("Cleaning a pair removes old fluid marks for good, and new marks still appear.", CalandraH, adult: true), // PR #91
            Fixed("Paused GPose actors no longer inherit shaft movement from outside GPose.", CalandraH, adult: true)), // PR #89
        new("0.1.1739",
            Improved("Switching the selfie stick on or off keeps the camera steady.", CandyAppleUwU), // aa5df5f8
            Fixed("Your elbow stays clear of your body when you turn for a selfie.", CandyAppleUwU)), // 45e3ec43
        new("0.1.1736",
            New("Add captions and shapes to photos, then save and copy the shot with Capture.", CandyAppleUwU), // c405ca5a, f8cd0c26
            New("Make nearby characters look at the camera on your screen.", CandyAppleUwU), // cad8e81e
            Improved("The rear camera sits at eye level and zooms smoothly as you walk.", CandyAppleUwU), // 9feebcfd
            Fixed("Phone expressions stay in place during emotes.", CandyAppleUwU)), // 0327c852
        new("0.1.1716",
            Improved("Pairs look at their phones and move their selfie sticks more smoothly.", CandyAppleUwU), // d932cfc7, 2784cb5f
            Fixed("Leaning no longer tips a pair's phone away from the shot.", CandyAppleUwU)), // 578c4584
        new("0.1.1715",
            Improved("Use either hand button to grab with your free hand while holding the phone.", CandyAppleUwU), // aff48f27
            Improved("Your grip fits the phone and your whole arm reaches out for a selfie.", CandyAppleUwU), // 0be2df8f, 265b2bfc
            Fixed("Forearms take the shorter turn when you pose a hand.", CandyAppleUwU)), // 74939e03
        new("0.1.1700",
            Improved("Consent switches are easier to see on dark themes.", AdysonLN), // PR #84
            Improved("Switches use your theme's check mark colour.", CandyAppleUwU), // 04aa8978
            Fixed("Pair emotes handle crossed invitations and differences between players' clocks.", AdysonLN)), // PR #85
        new("0.1.1697",
            Improved("Emotes keep their own expressions unless you choose to override them.", CandyAppleUwU), // fac49872
            Improved("Outlines make inactive buttons easier to spot in Signs and Faces.", CandyAppleUwU)), // d760a06d
        new("0.1.1694",
            New("Use a selfie stick, adjust zoom and move your arm with the mouse wheel.", CandyAppleUwU), // 156ae20a, ebd91727
            New("Combine two expressions, save favourites and match faces to hand signs.", CandyAppleUwU), // 34424c0d, ac2a36f4
            Improved("STOP ALL clears signs and faces too.", CandyAppleUwU), // 3d69742c
            Fixed("Appearance changes can redraw the original character while a pair copy is active.", Zurazan), // PR #76, 302b8484
            Fixed("Your character stays in Brio's GPose list while helper objects stay out of it.", Nyotee)), // PR #82
        new("0.1.1660",
            Improved("Both partners can give and receive oral at the same time.", CandyAppleUwU, adult: true)), // 368fda99
        new("0.1.1657",
            New("Wear a synced idle expression and position gestures in the Hand Signs window.", CandyAppleUwU), // 468b9dad, 355b8a8b
            New("Search settings, save favourites and start from the new overview.", AdysonLN), // PR #74
            Improved("Adjust leash volume, switch chain sounds off and get sound alerts for requests.", CalandraH), // PR #70 and #71
            Fixed("Resting hands no longer jump away from the forearm.", CandyAppleUwU)), // 75f0181c
        new("0.1.1610",
            Improved("Your free hand can grab your other arm while it holds something.", CandyAppleUwU), // 69088cca
            Fixed("A second hand placed on your body follows the skin moved by the first.", CandyAppleUwU)), // 1a78a04a
        new("0.1.1607",
            Improved("Sync updates that arrive before a direct pair loads are kept until they appear.", CandyAppleUwU), // ab272735
            Fixed("Hugs, grab twists and hand positioning no longer interfere with other synced actions.", CandyAppleUwU), // cfde9035
            Fixed("Climax groups now include partners added from either side.", CandyAppleUwU, adult: true)), // 4732b95f
        new("0.1.1606",
            Fixed("Elbows keep their bend instead of shaking or clipping through the body.", link0402)), // PR #67
        new("0.1.1605",
            Improved("Oral poses adjust to fit the mouth more smoothly.", link0402, adult: true), // PR #66
            Fixed("Customize+ face scaling no longer applies twice.", link0402), // PR #65
            Fixed("Expressions no longer leave a lingering smirk.", CandyAppleUwU)), // 5806ff69
        new("0.1.1603",
            Improved("Pick stroking or tapping separately for each hand.", CandyAppleUwU, adult: true), // f987deab
            Fixed("Invisible Emperor's New gear no longer counts as a chastity cage.", CandyAppleUwU, adult: true)), // 21cf6e8e
        new("0.1.1601",
            Fixed("Moans no longer play when a character's mouth is busy during oral.", CandyAppleUwU, adult: true)), // 5daa2816
        new("0.1.1600",
            New("Carry someone in front of you or lift them with one hand.", CandyAppleUwU), // 4f13d745
            New("Set equipment pieces as chastity cages and enable them per preset.", CandyAppleUwU, adult: true), // 3b1e670c
            Improved("Chest grabs now require DPS consent for milking or climax.", CandyAppleUwU, adult: true), // bdb5b5a8
            Fixed("Actors keep collections set by other plugins without repeatedly redrawing.", CandyAppleUwU)), // 3fcc5162
        new("0.1.1584",
            New("Grab a tail or use Drag by Tail to lead someone by it.", link0402), // PR #63
            New("Control toys from the phone and choose which movements drive each device.", link0402, adult: true), // PR #61 and #64
            Improved("Off-screen characters take less work to pose.", CandyAppleUwU), // d896ea7e
            Fixed("Hair and tail grabs follow crouched characters more accurately.", CandyAppleUwU)), // e96fd63f
        new("0.1.1519",
            Improved("DPS presets save all DPS settings, including anatomy overrides.", adult: true),
            Improved("Edit keybinds in Settings or during the introduction.", CalandraH), // PR #54
            Fixed("Logging out after a scene partner disappears no longer causes a crash.", FirstMelody), // PR #50
            Fixed("Fluid marks stay visible through outfit changes.", CalandraH, adult: true)), // PR #53
        new("0.1.1514",
            New("Hide your own head in first person with the POV option."),
            New("Choose between five chest grab modes and set a key for milking.", adult: true),
            Improved("Scroll through 32 crouch positions, from standing to a deep squat or kneeling."),
            Fixed("Expressions preserve custom face shapes.")),
        new("0.1.1464",
            Fixed("Both characters in a pair's DPS follow speed changes immediately, including a return to normal speed.", adult: true)),
        new("0.1.1463",
            New("Use the /sweep emote to clear fluid from the floor within one metre.", adult: true)),
        new("0.1.1461",
            New("Choose between a centred consent prompt and a Dalamud notification.", AdysonLN), // PR #47
            New("Hold Ctrl and scroll to zoom the main window.", Nyotee), // PR #46
            New("Set up squirting and lactation in Liquids and trigger them from the heart, including in GPose.", adult: true),
            Improved("Switch between Hold and Toggle directly from the Kiss Target shortcut menu.")),
        new("0.1.1438",
            Improved("Your head stays aimed at your target when you lean or crouch to grab."),
            Improved("Reset individual DPS sliders and dropdowns with the arrow beside each control.", adult: true),
            Fixed("Customize+ arm and shoulder scaling no longer pulls a hand out of position during fingering.", adult: true)),
        new("0.1.1434",
            New("Set mouth distance separately for front and rear licking.", adult: true),
            Improved("Keep grabs, held hands and kisses when entering or leaving GPose."),
            Fixed("Oral poses stay aligned in GPose when kneeling.", adult: true)),
        new("0.1.1427",
            Improved("Switch dangling limbs on or off independently for each side."),
            Fixed("Turning to grab someone keeps your head facing your target.")),
        new("0.1.1423",
            New("Create actors from your own appearance or a saved look and move several into a scene."),
            New("Use Actor Controls to grab, slap, kiss or crouch as the selected actor."),
            Improved("Bring an active DPS scene into GPose and control each actor separately.", adult: true)),
        new("0.1.1385",
            New("Choose front or rear contact for fingering and oral, and set separate distances for scene sounds.", adult: true),
            New("Track climax progress on the heart and see minimum and maximum depth on the bars.", adult: true),
            Improved("Resize the GPose window to make room for more controls.", link0402), // PR #41
            Improved("Free-mode leashes no longer slow down or pull the holder.")),
        new("0.1.1356",
            New("Aim a climax and share the result with pairs, or use Clean All to clear the effects.", adult: true),
            New("Added a chest contact spot with hand placement and depth controls.", adult: true),
            Improved("Set DPS speed as high as four times normal.", adult: true),
            Fixed("Crouching no longer shifts the shaft away from the body.", adult: true)),
        new("0.1.1297",
            New("Click on your lips to set the contact point for kisses."),
            Improved("Right-click Kiss Target for sounds, lip placement and the shortcut.")),
        new("0.1.1295",
            Improved("Adjust carry rotation alongside position.")),
        new("0.1.1294",
            New("Turn stats tracking on or off and reset the counts."),
            New("Use /slappy cum to trigger a climax.", adult: true),
            New("Keep Loose Limbs active with the Perma Dangle switch.", adult: true)),
        new("0.1.1287",
            New("Fine-tune alignment and sync animations from the DPS window.", adult: true),
            Fixed("Ending a scene restores normal animation speed.", adult: true),
            Fixed("Nearby scenes no longer open your own climax controls.", adult: true)),
        new("0.1.1280",
            New("Added switches for fluid effects and Perma Soft.", adult: true),
            Improved("Puddles grow gradually over time.", adult: true)),
        new("0.1.1278",
            New("Test placement in Configure Holes and fade the character to see the test toy.", adult: true),
            Improved("The compact header now uses the same stacked Discord and Ko-Fi links as the full header.")),
        new("0.1.1273",
            New("Carry someone on one shoulder, on both shoulders or on each arm."),
            New("Choose two-handed and face-to-face holds from the pose menu."),
            Improved("Held hands stay connected through kisses."),
            Fixed("Shoulder carries keep hands and legs steady.")),
        new("0.1.1251",
            Improved("Use the plugin in the PvP lobby. It stays off during matches."),
            Improved("Pairs see group finishes and speed changes in sync, even after a redraw.", adult: true),
            Fixed("The carrier's tail no longer shakes.", noidontwantowork)), // fb62871e
        new("0.1.1245",
            Fixed("Resizing windows no longer cuts off or shrinks their contents.")),
        new("0.1.1244",
            New("Float up to six targets as balloons from the Fun row and customise their ropes and colours."),
            New("Choose a loose limb style and share it with pairs."),
            New("Control speed, depth and climax per actor in the GPose DPS window.", adult: true),
            Fixed("Released NPC balloons float away instead of vanishing immediately.")),
        new("0.1.1214",
            Improved("Scaled text now supports Greek, Cyrillic, Chinese and Korean."),
            Fixed("Mod folders with non-English names load correctly."),
            Fixed("Reloading gear no longer resets the soft state.", adult: true)),
        new("0.1.1206",
            New("Grab, pull, slap or hold a lock of hair.", link0402), // PR #29
            New("Save presets in Configure Holes and switch between them per actor in GPose.", adult: true),
            New("Added oral head movement and licking.", link0402, adult: true), // PR #31
            New("Open the climax heart from the DPS window.", adult: true),
            Improved("Click section titles to expand them. Text stays sharper as you enlarge a window.", Nyotee), // PR #32
            Improved("Auto-pairs come online faster and receive your state as soon as they're ready.")),
        new("0.1.1190",
            New("Give each GPose actor separate DPS settings and load presets for the selected actor.", adult: true),
            New("Control solo and group climaxes with the heart and scroll over it to adjust speed.", adult: true),
            New("Pairs can see fluid effects on skin and floors, with optional belly swelling.", adult: true),
            New("Added toy controls with a dedicated Stop All Toys shortcut.", link0402, adult: true), // PR #26
            New("Choose Hold or Toggle for either kiss shortcut.", link0402), // PR #24
            New("Hand DPS now supports fingering.", link0402, adult: true), // PR #23 (fingering only)
            Fixed("Controller speakers no longer take over plugin audio when matching the game output.")),
        new("0.1.1035",
            Fixed("Fixed crashes when releasing audio devices on Wine and Proton, including Steam Deck.")),
        new("0.1.1034",
            Improved("Lalafell characters can now initiate hugs.")),
        new("0.1.1033",
            New("End individual actions with the stop buttons in the Right Now list."),
            Fixed("Audio device tracking skips Wine and Proton to avoid crashes.")),
        new("0.1.1031",
            New("Use the left hand, right hand or both hands with the local test toy.", adult: true)),
        new("0.1.1029",
            New("Use /slappy on, /slappy off or /slappy toggle to control the plugin."),
            Improved("Plugin sounds follow the game's active audio device.")),
        new("0.1.1027",
            Fixed("Fixed a crash when temporary walking companions disappeared with gear effects still active.")),
        new("0.1.1026",
            New("Apply Loose Limbs to nearby NPCs and cutscene characters on your screen."),
            Improved("Chest movement works with more body mods.", adult: true)),
        new("0.1.1023",
            Fixed("The test toy keeps reactions and sounds steady between strokes.", adult: true)),
        new("0.1.1022",
            New("Choose whether the DPS window opens automatically when a session starts.", adult: true)),
        new("0.1.1021",
            New("Loose Limbs now includes the head, hands, fingers, feet and tail."),
            Improved("Hands that are busy grabbing stay in place.")),
        new("0.1.1019",
            New("Search both direct pairs and auto-pairs."),
            Improved("Pair actions stay visible when the list is narrow."),
            Improved("The test toy remembers speed, scale and the selected spot between sessions.", adult: true)),
        new("0.1.994",
            Fixed("The oral test toy follows the direction of your head.", adult: true)),
        new("0.1.993",
            New("Try DPS spots locally with an adjustable test toy without changing your stats.", adult: true)),
        new("0.1.983",
            New("Show the number of nearby pairs in the server info bar."),
            New("Switch sound types on and off separately and set their audible range."),
            Fixed("Auto-pairs survive brief redraws."),
            Fixed("Modifier shortcuts no longer trigger the bare key.", link0402)), // PR #8, cfcad112
        new("0.1.974",
            New("Right-click main window buttons to bind a key or copy a command."),
            Improved("The main window switches to a compact layout at narrow widths. Together and Fun can fold away.")),
        new("0.1.967",
            Improved("Pairs now see matching stroke speed, length and timing.", adult: true)),
        new("0.1.965",
            Improved("Hand movements and grip angles sync more closely between pairs.", adult: true)),
        new("0.1.963",
            Improved("Grabbing in a crowd takes less work by skipping distant and off-screen characters.")),
        new("0.1.961",
            New("Save and load DPS presets for GPose actors and pose both hands at once.", adult: true)),
        new("0.1.957",
            New("Stats now tracks hand strokes given and received.", adult: true)),
        new("0.1.956",
            Fixed("DPS requests end when declined or after 40 seconds without a response.", adult: true)),
        new("0.1.955",
            Improved("Pairs see your reactive expression settings and strength.", adult: true)),
        new("0.1.954",
            New("Stats now counts hugs, fight kills and deaths."),
            New("Choose either hand or both for DPS and adjust speed, length and grip.", adult: true),
            New("Choose whether to align positions and sync animations when DPS starts.", adult: true)),
        new("0.1.934",
            New("Wrap both arms around a nearby target with the Hug button, shortcut or /slappy hug.")),
        new("0.1.931",
            Improved("Adjust spacing up to two metres forward or back when holding hands.")),
        new("0.1.929",
            New("Set a dyed underwear layer so clothing comes off in two stages.", adult: true)),
        new("0.1.927",
            New("Kneel to kiss the top of a minion's head."),
            New("Reopen the welcome guide with /slappy intro."),
            Improved("Carried NPCs put their weapons away until you set them down.")),
        new("0.1.919",
            Fixed("Dangling hips and legs no longer pull weapons out of place.")),
        new("0.1.916",
            Fixed("Weapons follow dangling limbs instead of floating in place.")),
        new("0.1.915",
            New("A welcome guide walks you through consent, keybinds and commands on first use."),
            New("Switch spots during DPS without realigning or restart nearby animations together.", adult: true),
            Fixed("Reactive expressions ease off so the kiss animation can show.")),
        new("0.1.910",
            New("Added reactive expressions based on the game's own facial animations.")),
        new("0.1.905",
            New("Line up DPS partners automatically with temporary Simple Heels offsets.", adult: true),
            Improved("Fold the DPS section away in the main window.", adult: true),
            Fixed("Seated characters keep their legs in place during kisses and grabs.")),
        new("0.1.897",
            New("Use Kiss Target for a short kiss, with a consent prompt when needed.")),
        new("0.1.894",
            Improved("Resize and scroll through Settings without changing the text size."),
            Fixed("Characters keep separate sync codes and pairs when you run multiple game clients.")),
        new("0.1.888",
            Improved("Drag window edges to resize proportionally. Each window remembers its size.")),
        new("0.1.887",
            New("See active interactions under Right Now and end them together with STOP ALL."),
            New("View your counts in the Stats window and confirm before resetting them."),
            Improved("Active DPS settings light up while in use.", adult: true)),
        new("0.1.877",
            New("Use multiple DPS links at once and set starting offsets for each spot.", adult: true),
            New("Added synced voice choices and mouth movements that follow the pace of oral scenes.", adult: true)),
        new("0.1.861",
            Improved("Grab or slap anywhere you can reach on a character's skin.")),
        new("0.1.860",
            New("Pose grabs and kisses on selected GPose actors and export poses for Brio."),
            New("Choose hand-holding poses, swap sides and adjust the distance between partners."),
            Improved("Shoulders lift and the torso turns to help your hands reach.")),
        new("0.1.811",
            New("Choose a jiggle style for each body part or apply one style everywhere.", adult: true),
            Fixed("Hands move more smoothly when grabbing, releasing or crouching.")),
        new("0.1.802",
            New("Hold the Target Lip Kiss shortcut to kiss your target or the nearest available person."),
            Improved("Sounds respond to the game's master, effects and voice volume settings."),
            Fixed("Hands stay in position when kissing someone you carry.")),
        new("0.1.793",
            New("Let arms, legs, torso and hips hang with gravity using Loose Limbs. Pairs see the movement too."),
            New("Set permissions separately for each type of interaction with auto-pairs."),
            New("A dedicated DPS window opens when a session starts.", adult: true)),
        new("0.1.761",
            Improved("Keybind rows show which other inputs go with each action."),
            Fixed("When shortcuts overlap, the longer key combination wins.")),
        new("0.1.755",
            New("Bind keys for Carry and Leash."),
            Improved("Find shortcuts together in the Keybinds tab and reset individual pairs to your defaults.")),
        new("0.1.750",
            New("Count kisses given and received."),
            New("Hide the hand lock and mirror indicators independently.")),
        new("0.1.748",
            Improved("Reaching high above your shoulder lifts you onto your toes.")),
        new("0.1.747",
            Fixed("Reconnect with a new sync code after the old one goes quiet.")),
        new("0.1.746",
            Improved("Saved connections using the old default sync server move to the new address automatically.")),
        new("0.1.745",
            Fixed("Corrected DPS bending when body scaling left inaccurate offsets behind.", adult: true)),
        new("0.1.742",
            Improved("Matching heights for a moving kiss takes less work."),
            Fixed("Kissing while carrying someone no longer tries to adjust both characters as if they were standing.")),
        new("0.1.741",
            New("Bind the left hand, right hand and slide actions to your preferred keys or mouse buttons."),
            Fixed("Assigning a mouse button no longer activates the binding control again on release.")),
        new("0.1.739",
            Improved("The Dev button moved beside Discord for players with a developer key.")),
        new("0.1.738",
            Improved("With kiss sounds enabled, holding a kiss repeats the sound once a second.")),
        new("0.1.737",
            New("Hold the crouch key and scroll to bend your knees, kneel or sit back on your heels."),
            New("Limit shortcuts by job, HUD layout or whether your weapon is drawn."),
            Improved("Both characters can adjust their height to meet for a standing kiss.")),
        new("0.1.721",
            New("Tap to slap, hold to grab and pull, or lock your hands in place."),
            New("Pair with friends to see each other's interactions, hold hands and walk together.")),
    ];
}
