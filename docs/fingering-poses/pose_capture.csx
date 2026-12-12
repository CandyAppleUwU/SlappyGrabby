// read-only: the player's arms and hands as posed now, against her hips and her pussy spot (as Slappy has it)
var p = PluginInstance("GrabbySlappy");
var t = p.GetType();
var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static;
var me = Objects.LocalPlayer.Address;
var model = new Dictionary<string, (System.Numerics.Vector3 T, System.Numerics.Quaternion R)>();
var local = new Dictionary<string, System.Numerics.Quaternion>();
void Collect(object list, bool isLocal) {
    foreach(var part in (System.Collections.IEnumerable)list) {
        var node = (System.Text.Json.Nodes.JsonNode)part;
        if((int)node["partial"] != 0) continue;
        if(node["bones"] is not System.Text.Json.Nodes.JsonArray arr) continue;
        foreach(var b in arr) {
            var name = (string)b["name"];
            var tt = (System.Text.Json.Nodes.JsonArray)b["t"]; var rr = (System.Text.Json.Nodes.JsonArray)b["r"];
            var tv = new System.Numerics.Vector3((float)(double)tt[0], (float)(double)tt[1], (float)(double)tt[2]);
            var rv = new System.Numerics.Quaternion((float)(double)rr[0], (float)(double)rr[1], (float)(double)rr[2], (float)(double)rr[3]);
            if(isLocal) local[name] = rv; else model[name] = (tv, rv);
        }
    }
}
Collect(Bones(0, null, false), false);
Collect(Bones(0, null, true), true);
// her body frame at the hips: origin the hip-joint midpoint, left, up (pelvis to chest), front = left x up
var hipL = model["j_asi_a_l"].T; var hipR = model["j_asi_a_r"].T; var o = (hipL + hipR) / 2;
var left = System.Numerics.Vector3.Normalize(hipL - hipR);
var upRaw = model["j_sebo_c"].T - model["j_kosi"].T;
var front = System.Numerics.Vector3.Normalize(System.Numerics.Vector3.Cross(left, upRaw));
var up = System.Numerics.Vector3.Cross(front, left);
string F(System.Numerics.Vector3 v) { var d = v - o; return $"{System.Numerics.Vector3.Dot(d, left)*100:0.0} {System.Numerics.Vector3.Dot(d, up)*100:0.0} {System.Numerics.Vector3.Dot(d, front)*100:0.0}"; }
string D(System.Numerics.Vector3 d) => $"{System.Numerics.Vector3.Dot(d, left):0.00} {System.Numerics.Vector3.Dot(d, up):0.00} {System.Numerics.Vector3.Dot(d, front):0.00}";
string Q(System.Numerics.Quaternion q) => $"{q.X:0.0000} {q.Y:0.0000} {q.Z:0.0000} {q.W:0.0000}";
// her pussy spot as fingering uses it (world -> model)
var rootArgs = new object[] { me, null, null, null };
t.GetMethod("Root", flags).Invoke(p, rootArgs);
var rootAt = (System.Numerics.Vector3)rootArgs[1]; var rootTurn = (System.Numerics.Quaternion)rootArgs[2]; var rootScale = (System.Numerics.Vector3)rootArgs[3];
var hole = t.GetMethod("DpsHoleFor", flags).Invoke(p, new object[] { me, 0 });
var spotArgs = new object[] { me, hole, null, null, null };
var okSpot = (bool)t.GetMethod("FingerSpot", flags).Invoke(p, spotArgs);
var inv = System.Numerics.Quaternion.Inverse(rootTurn);
var at = System.Numerics.Vector3.Transform((System.Numerics.Vector3)spotArgs[2] - rootAt, inv) / rootScale;
var way = System.Numerics.Vector3.Transform((System.Numerics.Vector3)spotArgs[3], inv);
var clitSide = System.Numerics.Vector3.Transform((System.Numerics.Vector3)spotArgs[4], inv);
// (FingerSpot fails while posed by hand: the hole worked out here from its setup - j_kosi + At in its frame, moved by StartBy in her body's axes)
var holeAt = (System.Numerics.Vector3)Get(hole, "At"); var holeWay = (System.Numerics.Vector3)Get(hole, "Way"); var startBy = (System.Numerics.Vector3)Get(hole, "StartBy");
var kosi = model["j_kosi"];
var spotModel = kosi.T + System.Numerics.Vector3.Transform(holeAt, kosi.R) + left * startBy.X + up * startBy.Y + front * startBy.Z;
var wayModel = System.Numerics.Vector3.Normalize(System.Numerics.Vector3.Transform(holeWay, kosi.R));
var names = new[] { "j_kosi", "j_sebo_a", "j_sebo_b", "j_sebo_c", "j_asi_a_l", "j_asi_a_r", "j_asi_b_l", "j_asi_b_r" };
var arm = new[] { "j_sako", "j_ude_a", "j_ude_b", "j_te", "j_oya_a", "j_oya_b", "j_hito_a", "j_hito_b", "iv_hito_c", "j_naka_a", "j_naka_b", "iv_naka_c", "j_kusu_a", "j_kusu_b", "iv_kusu_c", "j_ko_a", "j_ko_b", "iv_ko_c" };
var body = names.Where(model.ContainsKey).Select(n => $"{n}: {F(model[n].T)}").ToList();
var sides = new Dictionary<string, List<string>>();
foreach(var s in new[] { "l", "r" }) {
    var rows = new List<string>();
    foreach(var a in arm) {
        var n = $"{a}_{s}";
        if(!model.ContainsKey(n)) continue;
        rows.Add($"{n}: pos {F(model[n].T)} | local {Q(local.TryGetValue(n, out var lq) ? lq : default)} | model {Q(model[n].R)}");
    }
    sides[s] = rows;
}
new {
    note = "positions cm in her hip frame: left up front, origin hip-joint midpoint; quats x y z w",
    okSpot, rootScale = rootScale.Y,
    entrance = okSpot ? F(at) : null, wayIn = okSpot ? D(way) : null, clitSide = okSpot ? D(clitSide) : null,
    entranceFromSetup = F(spotModel), wayFromSetup = D(wayModel),
    hipFrame = new { left = D(left), up = D(up), front = D(front) },
    kosiModelRot = Q(model["j_kosi"].R),
    body, left = sides["l"], right = sides["r"]
}
