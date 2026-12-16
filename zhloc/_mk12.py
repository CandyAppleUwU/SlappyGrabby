# -*- coding: utf-8 -*-
"""生成 zh_map12.tsv：0.1.1356 上游新增/改写的可见文案补译。"""
import os, re, sys
HERE = os.path.dirname(os.path.abspath(__file__))
SRC = os.path.join(os.path.dirname(HERE), 'GrabbySlappy', 'GrabbySlappy')
OUT = os.path.join(HERE, 'zh_map12.tsv')

P = [
 # ---- Dev / tests ----
 (r'''Reset move / rotate##testclone''', '重置 移动 / 旋转##testclone'),
 (r'''Lock into my animation##testclone''', '锁定到我的动画##testclone'),
 (r'''Let it go##testcloneanim''', '放开它##testcloneanim'),
 (r'''Freeze its animation##testclonefreeze''', '冻结它的动画##testclonefreeze'),
 (r'''It does what you're doing now, and stays in it''', '它做你现在正在做的事，并保持在这个动作里'),
 (r'''animation let go''', '动画已放开'),
 (r'''locked into your animation ({mine})''', '已锁定到你的动画（{mine}）'),
 (r'''no animation of yours to copy''', '没有你的动画可复制'),
 (r'''copy #{index} made (object {copy->ObjectIndex})''', '复制体 #{index} 已生成（对象 {copy->ObjectIndex}）'),
 (r'''This race / body ({raceKey}) only - on top of the above:''', '仅这个种族 / 体型（{raceKey}）—— 在上面基础上额外：'),
 (r'''A ring on the ground round you, this far out (0: none).''', '你脚下地面上的一圈光环，半径这么大（0：无）。'),
 (r'''For reference: posing 16 m from the camera (5 m round you), fluid on pairs 4 m, jiggle 18 m.''', '参考：摆姿距相机 16 m（你周围 5 m），配对体液 4 m，晃动 18 m。'),
 (r'''Full-size puddle under me##devpuddle''', '我脚下全尺寸水洼##devpuddle'),
 (r'''{key} ({id})''', '{key}（{id}）'),
 # ---- Dps windows ----
 (r'''Back / forward''', '后 / 前'),
 (r'''Down / up''', '下 / 上'),
 (r'''Align nudge''', '对齐微调'),
 (r'''Align nudge: move or turn yourself a little in a DPS''', '对齐微调：在 DPS 中稍微移动或转动你自己'),
 (r'''Put the align nudge away''', '收起对齐微调'),
 (r'''Moves and turns you a little - on top of where auto align put you, if it did.''', '让你稍微移动和转向——叠加在自动对齐已经放好的位置之上（如果有）。'),
 (r'''For while you're in a DPS.''', '用于你在 DPS 中的时候。'),
 (r'''Your character drawn see-through to place the spots - on your screen only, while this window's open''', '你的角色透明绘制以便放置点位——仅在你的屏幕上，此窗口打开时有效'),
 (r'''Test Toy###holetoysettings''', '测试玩具###holetoysettings'),
 # ---- Settings window ----
 (r'''L Hand''', '左手'),
 (r'''R Hand''', '右手'),
 (r'''Sync Animations''', '同步动画'),
 (r'''Start everyone's DPS animations around you over together - on your screen''', '让你周围所有人的 DPS 动画一起重新播放——仅在你的屏幕上'),
 (r'''Kiss sound:''', '亲吻音效：'),
 (r'''The heart, with its buttons - Cum, Clean up (/slappy climax)''', '爱心，带按钮—— 射精、清理（/slappy climax）'),
 (r'''The heart: away again (/slappy climax)''', '爱心：再次收起（/slappy climax）'),
 (r'''Your target on a string, floating above your hand like a balloon - an NPC or a pair. Nobody targeted: the Balloons window.  (/slappy balloon)''', '你的目标被绳子拴着，像气球一样飘在你手上方——NPC 或配对对象。没选中目标：显示气球窗口。（/slappy balloon）'),
 # ---- Options ----
 (r'''Body bob##titsbob''', '身体起伏##titsbob'),
 (r'''Breast movement##titsmove''', '胸部运动##titsmove'),
 (r'''Mirror tits##titsmirror''', '镜像胸部##titsmirror'),
 (r'''One goes up as the other goes down.''', '一个上升，另一个就下降。'),
 (r'''How deep between them it sits: more, closer to your chest (right-click: 0)''', '夹在中间有多深：越大越贴近你的胸口（右键：0）'),
 (r'''Head bobbing##oralbob''', '头部摆动##oralbob'),
 (r'''Your head bobs back and forth on it by itself - on a penis. Your setting: pairs see your head bob as you set it.''', '你的头部自行前后摆动——在阴茎上。你的设置：配对对象看到的头部摆动跟你设定的一致。'),
 (r'''Pussy licking###dpslicking''', '舔舐私处###dpslicking'),
 (r'''Your head licks up and down by itself on a pussy (no penis showing).''', '你的头部自行上下舔舐私处（不显示阴茎）。'),
 (r'''Tongue out##oraltongue''', '伸出舌头##oraltongue'),
 (r'''Lick sounds##orallickvolume''', '舔舐音效##orallickvolume'),
 (r'''How long each lick is. The head nods and the body rocks a little, so the lips move up and down across the clit by a quarter of this.''', '每次舔舐的时长。头部点头、身体轻晃，所以嘴唇会在阴蒂上上下移动这值的四分之一。'),
 (r'''How loud the licks are. Higher = louder, Lower = quieter.''', '舔舐的音量。越高越响，越低越轻。'),
 (r'''Then click the {DpsNames[i]} on the actor: its start is put there.''', '然后在角色上点击 {DpsNames[i]}：其起点就设在那里。'),
 (r'''No DPS: you can come on each other - /slappy group''', '不用 DPS：你们可以互相射在对方身上—— /slappy group'),
 (r'''Group with target##cumgroup''', '与目标同组##cumgroup'),
 (r'''Clear group##cumgroup''', '清除组##cumgroup'),
 (r'''Track stats (Tracked locally, never sent anywhere)##statson''', '统计（本地统计，绝不发送到任何地方）##statson'),
 (r'''Show stats##statsshow''', '显示统计##statsshow'),
 (r'''Off: nothing is counted.''', '关闭：不统计任何东西。'),
 (r'''Reset stats##statsreset''', '重置统计##statsreset'),
 (r'''Reset all your stats to 0?''', '将所有统计重置为 0？'),
 (r'''Yes, reset##statsreset1''', '是的，重置##statsreset1'),
 (r'''Reset everything##statsreset2''', '全部重置##statsreset2'),
 (r'''Are you really sure? This can't be undone.''', '确定吗？此操作无法撤销。'),
 (r'''No one can grab or pull your hair - hands go to the head under it.''', '没人能抓或拉你的头发——手会落到头发下面的头上。'),
 (r'''Off: no cum shown at all - yours or anyone's. Only on your screen.''', '关闭：完全不显示液体——你的或任何人的。仅在你的屏幕上。'),
 (r'''Left / right##penisside''', '左 / 右##penisside'),
 (r'''Offset out / in##penissoftout''', '偏移 外 / 内##penissoftout'),
 (r'''Offset up / down##penissoftup''', '偏移 上 / 下##penissoftup'),
 (r'''How far to your left or right it may go, off where it'd point hard.''', '它可向你左右偏移多远，偏离硬起时的方向。'),
 (r'''Soft: moves it out from your body (+) or in (-). Ctrl+click to type.''', '疲软：让它向外离开身体（+）或向内（-）。Ctrl+点击 可输入数值。'),
 (r'''Soft: moves it up (+) or down (-). Ctrl+click to type.''', '疲软：让它向上（+）或向下（-）。Ctrl+点击 可输入数值。'),
 (r'''Perma soft##penispermasoft''', '永久疲软##penispermasoft'),
 (r'''Yours stays soft always - touched, used, whatever happens.''', '你的始终保持疲软——被摸、被用、无论发生什么。'),
 (r'''Fits what's in it##holesfit{which}''', '贴合其中的东西##holesfit{which}'),
 (r'''Opens as wide as it's thick.''', '张开的宽度与粗细一致。'),
 # ---- GPose ----
 (r'''Auto Open in GPose##gposeautoopen''', '在 GPose 中自动打开##gposeautoopen'),
 (r'''Configure Holes##gposeholes''', '配置洞##gposeholes'),
 (r'''Crouch to reach##gposecrouch''', '蹲下够到##gposecrouch'),
 # ---- Kiss ----
 (r'''Click the middle of your lips (Esc: cancel)''', '点击你嘴唇的中间（Esc：取消）'),
 (r'''Click your lips...##lipsset{id}''', '点击你的嘴唇……##lipsset{id}'),
 (r'''Set my lips##lipsset{id}''', '设置我的嘴唇##lipsset{id}'),
 (r'''If kisses miss your lips: click the middle of your lips on your character.''', '如果亲吻吻不到你的嘴唇：点击你角色嘴唇的中间。'),
 (r'''No sound##kisssounds{id}''', '无声音##kisssounds{id}'),
 # ---- Dangle ----
 (r'''As loose limbs first were.''', '像最初那样松垂的肢体。'),
 (r'''Slow drifting, as if underwater.''', '缓慢飘动，像在水下。'),
 (r'''Heavy and floppy - swings wide and slumps hard.''', '沉重松软——大幅摆动、重重下垂。'),
 (r'''Sags fast and barely bounces.''', '快速下垂，几乎不回弹。'),
 (r'''Springy - keeps swinging after you stop.''', '有弹性——停下后仍会继续摆动。'),
 (r'''Small, stiff movement - barely off the animation.''', '小幅僵硬的动作——几乎不离动画。'),
 (r'''Very wobbly, the short parts most of all.''', '非常摇摆，短的部位最明显。'),
 (r'''Perma Dangle##permadangle''', '永久垂挂##permadangle'),
 (r'''Your loose limbs stay on: STOP ALL and /slappy stop leave them be.''', '你的松垂肢体保持开启：STOP ALL 和 /slappy stop 不会关闭它们。'),
 # ---- Moans ----
 (r'''Chest Deep''', '胸部深处'),
 (r'''Heavy Breathing''', '沉重呼吸'),
 # ---- Toys ----
 (r'''({device.Motors} motors)''', '（{device.Motors} 个马达）'),
 # ---- LeashWindow / balloon ----
 (r'''+ Add Balloon''', '+ 添加气球'),
 (r'''A click on a balloon - or on their name here - yanks the string.''', '点击气球——或这里的名字——会猛拽绳子。'),
 (r'''Rope scale''', '绳子粗细'),
 (r'''The string thicker or thinner.''', '绳子更粗或更细。'),
 (r'''Let go of {plugin.NameOf(line.Actor)} - off they float''', '放开 {plugin.NameOf(line.Actor)}——它们就飘走'),
 (r'''Target someone first.''', '请先选中一个目标。'),
 (r'''Your target made a balloon.''', '你的目标变成了气球。'),
 (r'''Six is all your hands can hold.''', '六根就是你双手能拿的极限了。'),
 (r'''No balloons in GPose.''', 'GPose 中无法放气球。'),
 (r'''Mouse wheel: their leash shorter / longer. ''', '鼠标滚轮：缩短 / 拉长他们的锁链。 '),
 (r'''Drag onto another spot to move them there (onto someone: you swap them).\nRight-click: ''', r'拖动到另一个位置可把他们移到那里（拖到别人身上：你们互换）。\n右键： '),
 (r'''colours, let go.''', '颜色，松手。'),
 (r'''unclip.''', '解扣。'),
 # ---- Dps ----
 (r'''Click the {DpsNames[which]} on {GposeActorName(whoAt)} (Esc: cancel)''', '在 {GposeActorName(whoAt)} 身上点击 {DpsNames[which]}（Esc：取消）'),
 (r'''wants to go down on you (DPS).''', '想要为你口交（DPS）。'),
 (r'''wants your mouth on their pussy (DPS).''', '想要你的嘴在他们的私处上（DPS）。'),
 (r'''{name} ({seen[name]})''', '{name}（{seen[name]}）'),
 (r'''your mouth on {NameOf(who)}'s pussy''', '你的嘴在 {NameOf(who)} 的私处上'),
 (r'''yours between {NameOf(who)}'s breasts''', '你的夹在 {NameOf(who)} 的双乳之间'),
 # ---- CumAim ----
 (r'''Click where to aim (Esc: cancel)''', '点击瞄准位置（Esc：取消）'),
 # ---- ClimaxHeart ----
 (r'''Aimed cum''', '瞄准射精'),
 (r'''Clean all''', '全部清理'),
 # ---- HolePresets ----
 (r'''Hole preset''', '洞预设'),
 (r'''Save these spots as:''', '将这些位置保存为：'),
 (r'''Delete the hole preset \"{presets[holePresetDelete].Name}\"? This can't be undone.''', '删除洞预设 \\"{presets[holePresetDelete].Name}\\"？此操作无法撤销。'),
 # ---- HoldPoseData / CarryData ----
 (r'''arms round the neck''', '双臂环颈'),
 (r'''arms round the neck, held close''', '双臂环颈，紧抱'),
 (r'''by the neck''', '搂着脖子'),
 (r'''hands on the shoulders''', '双手搭肩'),
 (r'''on the left arm''', '在左臂上'),
 (r'''on the right arm''', '在右臂上'),
 (r'''stood on the shoulders''', '站在肩上'),
 (r'''tip fwd / back##carryrotx''', '前倾 / 后仰##carryrotx'),
 # ---- Dps chat / prompts ----
 (r'''[Slappy & Grabby] DPS: your mouth is on {NameOf(remote.Owner)}'s pussy. /slappy stop ends it.''', '[Slappy & Grabby] DPS：你的嘴在 {NameOf(remote.Owner)} 的私处上。/slappy stop 结束。'),
 (r'''[Slappy & Grabby] DPS: {NameOf(remote.Owner)} has their mouth on your pussy. /slappy stop ends it.''', '[Slappy & Grabby] DPS：{NameOf(remote.Owner)} 的嘴在你的私处上。/slappy stop 结束。'),
 (r'''[Slappy & Grabby] DPS: {NameOf(remote.Owner)} has yours between their breasts. /slappy stop ends it.''', '[Slappy & Grabby] DPS：{NameOf(remote.Owner)} 把你的夹在双乳之间。/slappy stop 结束。'),
 (r'''[Slappy & Grabby] DPS: {NameOf(remote.Owner)}'s is between your breasts. /slappy stop ends it.''', '[Slappy & Grabby] DPS：{NameOf(remote.Owner)} 的夹在你的双乳之间。/slappy stop 结束。'),
 (r'''[Slappy & Grabby] fighting {NameOf(against)} - keys 1-5 and F, or the fight bar. /slappy fight leave ends it.''', '[Slappy & Grabby] 正在和 {NameOf(against)} 对打——按键 1-5 和 F，或用对打条。/slappy fight leave 结束。'),
 (r'''[Slappy & Grabby] that isn't a player - only your pairs can be invited to a fight (NPCs and pets drawn as people can be fought directly).''', '[Slappy & Grabby] 那不是玩家——只有你的配对对象才能被邀请对打（NPC 和被画成人的宠物可以直接对打）。'),
 # ---- Undress ----
 (r'''[Slappy & Grabby] {NameOf(who)} is dressed again.''', '[Slappy & Grabby] {NameOf(who)} 已重新穿好。'),
 (r'''[Slappy & Grabby] Glamourer couldn't dress {NameOf(who)} again (code {result}).''', '[Slappy & Grabby] Glamourer 没能给 {NameOf(who)} 穿回去（代码 {result}）。'),
 (r'''[Slappy & Grabby] nothing is set to come off with your {UndressName(slot)} (the cog's Undress tab).''', '[Slappy & Grabby] 你的 {UndressName(slot)} 没有设置要一起脱掉的东西（齿轮里的脱衣标签页）。'),
 # ---- CumGroup ----
 (r'''[Slappy & Grabby] not here.''', '[Slappy & Grabby] 不在这里。'),
 (r'''[Slappy & Grabby] target a pair first.''', '[Slappy & Grabby] 请先选中一个配对对象。'),
 (r'''[Slappy & Grabby] {NameOf(remote.Owner)} is in your group - no DPS needed: you can come on each other.''', '[Slappy & Grabby] {NameOf(remote.Owner)} 在你的队伍里——不需要 DPS：你们可以互相射在对方身上。'),
 (r'''[Slappy & Grabby] {NameOf(remote.Owner)} is out of your group.''', '[Slappy & Grabby] {NameOf(remote.Owner)} 已离开你的队伍。'),
 (r'''[Slappy & Grabby] set up that hole first (Configure Holes)''', '[Slappy & Grabby] 请先设置那个洞（Configure Holes）'),
 (r'''[Slappy & Grabby] cum actors: {shown} shown ({ready} ready, {made} made - {kept} of them for what's kept). Pieces: {KeptCount} kept, {flying} flying, {settling} settling, {strands} strands.''', '[Slappy & Grabby] 液体对象：显示 {shown} 个（{ready} 就绪，{made} 已生成——其中 {kept} 个用于保留物）。部件：{KeptCount} 个保留，{flying} 个飞行中，{settling} 个沉降中，{strands} 条丝。'),
 # ---- Balloon ----
 (r'''[Slappy & Grabby] balloon: target someone first.''', '[Slappy & Grabby] 气球：请先选中一个目标。'),
 (r'''[Slappy & Grabby] balloon: everyone on your leash comes back down.''', '[Slappy & Grabby] 气球：你锁链上的所有人都回来落地。'),
 (r'''[Slappy & Grabby] balloon: everyone on your leash floats above your hand.''', '[Slappy & Grabby] 气球：你锁链上的所有人都飘到你手上方。'),
 (r'''[Slappy & Grabby] balloon: not in GPose.''', '[Slappy & Grabby] 气球：不在 GPose 中。'),
 (r'''[Slappy & Grabby] balloon: put who you carry down first.''', '[Slappy & Grabby] 气球：先把你抱着的人放下。'),
 (r'''[Slappy & Grabby] balloon: target someone first - they go on your leash and float above your hand.''', '[Slappy & Grabby] 气球：请先选中一个目标——他们会被挂上你的锁链并飘在你手上方。'),
 (r'''[Slappy & Grabby] balloon: {NameOf(target)} on your leash - up they go. /slappy balloon again on them: back down.''', '[Slappy & Grabby] 气球：{NameOf(target)} 已挂上你的锁链——飘起来了。再对他们 /slappy balloon 一次：落回来。'),
 # ---- Plugin / misc ----
 (r'''[Slappy & Grabby] already coming''', '[Slappy & Grabby] 已经在射了'),
 (r'''[Slappy & Grabby] not in the world right now''', '[Slappy & Grabby] 当前不在世界中'),
 (r'''[Slappy & Grabby] stats reset.''', '[Slappy & Grabby] 统计已重置。'),
 (r'''[Slappy & Grabby] freeze test: {blockedMoves} position / {blockedTurns} rotation updates blocked, ''', '[Slappy & Grabby] 冻结测试：已拦截 {blockedMoves} 次位置 / {blockedTurns} 次旋转更新，'),
 (r'''[Slappy & Grabby] hole preset \"{gone}\" deleted.''', '[Slappy & Grabby] 洞预设 \\"{gone}\\" 已删除。'),
 (r'''[Slappy & Grabby] hole preset \"{name}\" saved.''', '[Slappy & Grabby] 洞预设 \\"{name}\\" 已保存。'),
 (r'''[Slappy & Grabby] Bend: already recording.''', '[Slappy & Grabby] 弯曲：已经在录制。'),
 (r'''[Slappy & Grabby] Bend: recorded ({text.Length / 1024} KB) - in {path}''', '[Slappy & Grabby] 弯曲：已录制（{text.Length / 1024} KB）—— 位于 {path}'),
 (r'''[Slappy & Grabby] Bend: recording for {seconds:0.#} s...''', '[Slappy & Grabby] 弯曲：正在录制 {seconds:0.#} 秒...'),
 (r'''[Slappy & Grabby] Bend: the recording couldn't be saved - {ex.Message}''', '[Slappy & Grabby] 弯曲：录制保存失败—— {ex.Message}'),
 (r'''Open Slappy & Grabby settings. /slappy on | off: the whole plugin. /slappy stop (or letgo): let go of everything. /slappy clean: wipe all the cum around away (clean me: just you). /slappy climax: the heart's buttons out (again: away). /slappy cum: climax now. /slappy soft | hard: your penis (/slappy penis 0-100: how hard). /slappy flood (extreme) (pussy | anus): let it out. /slappy unleash: slip off a pair's leash.''', '打开 Slappy & Grabby 设置。 /slappy on | off：整个插件。 /slappy stop（或 letgo）：放开一切。 /slappy clean：清掉周围所有液体（clean me：只清你自己）。 /slappy climax：显示爱心按钮（again：收起）。 /slappy cum：立即高潮。 /slappy soft | hard：你的阴茎（/slappy penis 0-100：硬度）。 /slappy flood (extreme) (pussy | anus)：让它流出来。 /slappy unleash：解开配对对象的锁链。'),
 # ---- CloneSay / LeadWalk / WalkWithPair / Watchers ----
 (r'''you're swimming ({key}) - those you hold swim with you''', '你在游泳（{key}）——被你牵着的人和你一起游'),
 (r'''you stopped swimming (now {key})''', '你停止游泳了（现在 {key}）'),
 (r'''you're turning on the spot ({key}) - they turn with you''', '你在原地转向（{key}）——他们也跟你一起转'),
 (r'''leading object {obj->ObjectIndex} (kind {obj->ObjectKind}, moved on screen {l.UsePosition}, setting {config.KeepNpcsInView})''', '领着对象 {obj->ObjectIndex}（类型 {obj->ObjectKind}，屏幕上移动 {l.UsePosition}，设置 {config.KeepNpcsInView}）'),
 (r'''holding object {obj->ObjectIndex} - their real character, placed by us''', '握着对象 {obj->ObjectIndex}——他们的本体，由我们摆位'),
 (r'''on a mount - letting go of player object {obj->ObjectIndex}''', '在坐骑上——放开玩家对象 {obj->ObjectIndex}'),
 (r'''copy #{c.Index} comes along through the teleport''', '复制体 #{c.Index} 跟着一起传送'),
 (r'''copy #{c.Index} gone''', '复制体 #{c.Index} 消失了'),
 (r'''copy #{c.Index} had the wrong look - drawing it again (try {c.Redraws})''', '复制体 #{c.Index} 外观不对——重新绘制（第 {c.Redraws} 次尝试）'),
 (r'''copy #{c.Index} is here - holding hands again''', '复制体 #{c.Index} 到了——重新牵手'),
 (r'''copy #{c.Index} left behind''', '复制体 #{c.Index} 被落下了'),
 (r'''copy #{c.Index} moved in memory - following it''', '复制体 #{c.Index} 在内存中移动了——正在跟随'),
 (r'''copy #{c.Index} never got drawn after the teleport''', '复制体 #{c.Index} 传送后一直没有绘制出来'),
 (r'''copy #{c.Index} took over''', '复制体 #{c.Index} 接管了'),
 (r'''copy #{c.Index} was floating off - a new one''', '复制体 #{c.Index} 飘走了——换一个新的'),
 (r'''copy #{c.Index} was made in the water - out of it, made again on land''', '复制体 #{c.Index} 是在水里生成的——离开水，在陆地上重新生成'),
 (r'''Penumbra link to you undone for copy (object {objectIndex}): {result}''', 'Penumbra：已解除复制体（对象 {objectIndex}）与你的链接：{result}'),
 (r'''Penumbra: copy (object {copyIndex}) linked to them (object {originalIndex}): {result}''', 'Penumbra：复制体（对象 {copyIndex}）已链接到他们（对象 {originalIndex}）：{result}'),
 (r'''being led by object {((GameObjectStruct*)realLeader)->ObjectIndex} - their copy was missing, making it again''', '领着对象 {((GameObjectStruct*)realLeader)->ObjectIndex}——复制体不见了，重新做一个'),
 (r'''being led by object {obj->ObjectIndex} - a copy of them walks with you''', '领着对象 {obj->ObjectIndex}——他们的复制体跟你一起走'),
 (r'''being led by object {obj->ObjectIndex} - their real character walks with you''', '领着对象 {obj->ObjectIndex}——他们的本体跟你一起走'),
 (r'''watching object {obj->ObjectIndex} walk hand in hand - a copy of them''', '看着对象 {obj->ObjectIndex} 手牵手一起走——他们的复制体'),
 (r'''watching object {obj->ObjectIndex} walk hand in hand - their real character''', '看着对象 {obj->ObjectIndex} 手牵手一起走——他们的本体'),
 (r'''a ledge {ground - me.Y:0.0} m up right in front - short hop''', '正前方有 {ground - me.Y:0.0} m 高的台阶——小跳一下'),
 (r'''a pair, but not known as a player here - not told''', '是配对对象，但在这里不被识别为玩家——没有告知'),
 (r'''a synced pair - telling them where to walk''', '已同步的配对对象——正在告诉他们往哪走'),
 (r'''a {d - gapStart:0.0} m gap - running jump to land {d:0.0} m ahead (reach {longJumpReach:0.0} m)''', '{d - gapStart:0.0} m 的缺口——助跑跳到前方 {d:0.0} m 处（可达 {longJumpReach:0.0} m）'),
 (r'''stuck - jumping (try {stuckJumps})''', '卡住了——正在跳（第 {stuckJumps} 次尝试）'),
 (r'''click-to-move: point {clickQueue.Count} queued ({Vector3.Distance(hit, me.Position):0.0} m away)''', '点击移动：已排队 {clickQueue.Count} 个点（距离 {Vector3.Distance(hit, me.Position):0.0} m）'),
 (r'''their look changed (Mare?) - the copy made again with it (lifted {c.Lift:0.00})''', '他们的外观变了（Mare？）——用新外观重新生成复制体（抬升 {c.Lift:0.00}）'),
 (r'''Customize+ not reachable ({ex.GetType().Name}) - the copy has no body scaling''', 'Customize+ 不可达（{ex.GetType().Name}）——复制体没有身体缩放'),
 (r'''Customize+: no profile on them (code {code})''', 'Customize+：他们没有配置（代码 {code}）'),
 (r'''Customize+: their profile back on the real one (code {code})''', 'Customize+：他们的配置已还原到本体（代码 {code}）'),
 (r'''Customize+: their profile couldn't be read (code {code2})''', 'Customize+：读不到他们的配置（代码 {code2}）'),
 (r'''Customize+: their profile on the copy (code {code3})''', 'Customize+：他们的配置已套到复制体（代码 {code3}）'),
 # ---- FaceRecord / PenisMeasure ----
 (r'''{faceRecordFrames} frames written to face_record.jsonl in the plugin's folder.''', '{faceRecordFrames} 帧已写入插件目录下的 face_record.jsonl。'),
 (r'''the file's grown big ({faceRecordBytes / (1024 * 1024)} MB) - stopped. {faceRecordFrames} frames written.''', '文件太大了（{faceRecordBytes / (1024 * 1024)} MB）——已停止。已写入 {faceRecordFrames} 帧。'),
 (r'''writing failed - {e.Message}''', '写入失败—— {e.Message}'),
 (r'''not found: {file}''', '找不到：{file}'),
 (r'''Measured from the model: {radius * 200:0.0} cm thick ({distances.Count} points).''', '从模型测得：粗 {radius * 200:0.0} cm（{distances.Count} 个点）。'),
 (r'''Measured {radius * 200:0.0} cm thick, which can't be right - using the thickness setting.''', '测得粗 {radius * 200:0.0} cm，这不太对——改用粗细设置。'),
 (r'''No penis found: {files.Count} models, {loaded} read, {withBones} with shaft bones, {meshesUsing} meshes on them, {distances.Count} points - using the thickness setting.''', '没有找到阴茎：{files.Count} 个模型，读取了 {loaded} 个，{withBones} 个有柱体骨骼，{meshesUsing} 个网格使用它们，{distances.Count} 个点——改用粗细设置。'),
 # ---- HandSigns / DPS names (already applied to arrays in source) ----
 (r'''No \"signs\" in it.''', '其中没有 \\"signs\\"。'),
 # ---- Misc UI ----
 (r'''{SequencePartName}   ({clock.Elapsed.TotalSeconds - seqAt:0.0} / {total:0} s)''', '{SequencePartName}   （{clock.Elapsed.TotalSeconds - seqAt:0.0} / {total:0} 秒）'),
 (r'''{list[at].Name}  ({at + 1}/{list.Count})''', '{list[at].Name}  （{at + 1}/{list.Count}）'),
 (r'''wants to make you their balloon - floating above their hand on a string, walked along after them (/slappy unleash slips it off).''', '想把你变成他们的气球——拴在绳子上飘在他们手上方，跟着他们走（/slappy unleash 可以解开）。'),
]

def main():
    pairs = []
    seen = set()
    for old, new in P:
        if old in seen:
            print('DUP old:', old[:50]); continue
        seen.add(old)
        pairs.append(('"%s"' % old, '"%s"' % new))
    with open(OUT, 'w', encoding='utf-8', newline='\n') as f:
        for o, n in pairs:
            f.write('%s\t%s\n' % (o, n))
    print('zh_map12.tsv: %d 条' % len(pairs))
    # 校验每条 old 是否在 1356 源码里出现
    text = ''
    for root, _, files in os.walk(SRC):
        if 'obj' in root.split(os.sep) or 'bin' in root.split(os.sep):
            continue
        for fn in files:
            if fn.endswith('.cs'):
                text += open(os.path.join(root, fn), encoding='utf-8-sig').read() + '\n'
    miss = [o for o, n in pairs if o not in text]
    print('missing in source: %d' % len(miss))
    for o in miss:
        print('  ', o[:120])
    return 0

if __name__ == '__main__':
    sys.exit(main())