using System;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.Graphics.Scene;
using GameCharacter = FFXIVClientStructs.FFXIV.Client.Game.Character.Character;
using SceneObjectType = FFXIVClientStructs.FFXIV.Client.Graphics.Scene.ObjectType;

namespace GrabbySlappy;

// 变人：坐骑 / 宠物 / 挂饰 / 卡牌架 / 跟随坐骑的本体都不是人的模型，但 Glamourer 之类可以把它们画成人。
// 这种角色拿在手里、抱起来、亲、脱衣服时一律按"人"走 —— 判据只看**画出来的模型**
// （CharacterBase.GetModelType() == Human），不看 ObjectKind，也不看 ModelCharaId / CustomizeData：
// 本体数据还是宠物那套，只有画出来的东西变成了人。
public sealed partial class Plugin {
    /// <summary>它现在画出来的就是人的模型（不是它的设定：Glamourer、Mare 之类换的也算）。</summary>
    private static unsafe bool DrawIsHuman(nint actor) {
        if(actor == 0) return false;
        var draw = ((GameCharacter*)actor)->GameObject.DrawObject;
        if(draw == null || draw->Object.GetObjectType() != SceneObjectType.CharacterBase) return false;
        return ((CharacterBase*)draw)->GetModelType() == CharacterBase.ModelType.Human;
    }

    /// <summary>本体不是人（坐骑 8、宠物 9、挂饰 15、卡牌架 16、跟随坐骑 17），却被画成了人。</summary>
    /// <remarks>召唤物（宝石兽、Eos / Selene、机工炮台、百合铃之类）和陆行鸟伙伴的 ObjectKind 是 BattleNpc，不是
    /// Companion：它们的 BattleNpcSubKind 才是 Pet / Buddy。真正的 NPC 也是 BattleNpc，但子类不是这两个 ——
    /// 那种本来就是独立的人形身体，不算"被画成人的宠物"。</remarks>
    private static unsafe bool IsHumanizedPet(nint actor) {
        if(actor == 0) return false;
        var obj = (GameCharacter*)actor;
        var kind = obj->GameObject.ObjectKind;
        if(kind is not (ObjectKind.Mount or ObjectKind.Companion or ObjectKind.Ornament or ObjectKind.CardStand or ObjectKind.FollowMount or ObjectKind.BattleNpc)) return false;
        if(kind == ObjectKind.BattleNpc
           && obj->GameObject.BattleNpcSubKind is not (FFXIVClientStructs.FFXIV.Client.Game.Object.BattleNpcSubKind.Pet
               or FFXIVClientStructs.FFXIV.Client.Game.Object.BattleNpcSubKind.Buddy)) return false;
        return DrawIsHuman(actor);
    }

    /// <summary>它自己的时间线由它自己驱动（玩家，或者画成人的宠物）：我们只能改 base，替它播会被它自己的动画盖掉。</summary>
    private unsafe bool DrivesOwnTimeline(nint actor) =>
        actor != 0 && (((GameCharacter*)actor)->GameObject.ObjectKind == ObjectKind.Pc || IsHumanizedPet(actor));

    /// <summary>它正被我们牵着（真实角色被我们摆位），或者正被我们按在 idle 上。</summary>
    private bool LedByUs(nint actor) => held.ContainsKey(actor) || idled.ContainsKey(actor);

    /// <summary>它的 ObjectIndex（Glamourer 之类按这个认人）。</summary>
    private static unsafe int IndexOf(nint actor) => actor == 0 ? -1 : ((GameCharacter*)actor)->GameObject.ObjectIndex;

    /// <summary>能由我们本地直接改外观的角色：不是别的玩家，而且画出来是人（NPC、被人形化的宠物 / 坐骑）。
    /// （别的玩家归他们自己的游戏管，本地改只会被他们的同步盖回去。）</summary>
    private static unsafe bool LocalLookEditable(nint actor) {
        if(actor == 0) return false;
        if(((GameCharacter*)actor)->GameObject.ObjectKind == ObjectKind.Pc) return false;
        return DrawIsHuman(actor);
    }
}
