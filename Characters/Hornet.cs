using System.Collections.Generic;
using Godot;
using MegaCrit.Sts2.Core.Entities.Characters;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Characters;
using MegaCrit.Sts2.Core.Nodes.Vfx;
using SilksongMod.Assets;
using SilksongMod.Cards;
using SilksongMod.Mechanics;
using SilksongMod.Pools;
using SilksongMod.Relics;
using STS2RitsuLib.Scaffolding.Characters;
using STS2RitsuLib.Scaffolding.Visuals.StateMachine;

namespace SilksongMod.Characters;

/// <summary>
/// 可运行角色：新「大黄蜂（Hornet）」白板角色。
/// 使用大黄蜂专属美术、音频、卡框、能量球与灵丝 UI，采用标准 STS2 白板规则：
/// 50 最大生命、3 初始能量、标准 10 手牌上限，允许格挡与升级，无六身位/朝向/空中限制。
/// </summary>
public sealed class Hornet : ModCharacterTemplate<HornetCardPool, HornetRelicPool, HornetPotionPool>, ISilksongHornetCharacter
{
    /// <summary>
    /// 占位阶段复用铁甲战士的专属资源，避免缺失贴图/场景/音效导致报错。
    /// </summary>
    public override string PlaceholderCharacterId => "ironclad";

    /// <summary>
    /// 大黄蜂随模组默认直接解锁，不参与原版 *_EPOCH / 时间线解锁进度体系；
    /// 不重写 UnlocksAfterRunAsType（默认 null），也不注册任何 RequireEpoch 门控。
    /// </summary>
    public override bool RequiresEpochAndTimeline => false;

    public override CharacterGender Gender => CharacterGender.Feminine;

    public override Color NameColor => new Color("C94C3B");

    /// <summary>大黄蜂初始最大生命：50（开局 50/50，按设计定稿面板对齐）。</summary>
    public override int StartingHp => 50;

    /// <summary>标准白板初始能量：3。</summary>
    public override int MaxEnergy => 3;

    public override int StartingGold => 99;

    public override float AttackAnimDelay => 0.15f;

    public override float CastAnimDelay => 0.25f;

    /// <summary>
    /// 能量数字描边色：与 HornetEnergyCounter 的纯黑描边（#000000）保持一致，
    /// 用于联机状态栏等直接读取角色描边色的能量数字显示。
    /// </summary>
    public override Color EnergyLabelOutlineColor => new Color("000000FF");

    public override Color DialogueColor => new Color("590700");

    public override VfxColor SpeechBubbleColor => VfxColor.Red;

    public override Color MapDrawingColor => new Color("CB282B");

    public override Color RemoteTargetingLineColor => new Color("E15847FF");

    public override Color RemoteTargetingLineOutline => new Color("801212FF");

    /// <summary>
    /// 使用模组内部标记替代铁甲战士的 FMOD 选中音效；
    /// SfxCmd.Play 补丁会拦截该标记并播放 silksong_mod/audio/sfx/hornet_select.ogg。
    /// </summary>
    public override string CharacterSelectSfx => SilksongAssetPaths.HornetSelectSfxSentinel;

    public override string CharacterTransitionSfx => "event:/sfx/ui/wipe_ironclad";

    /// <summary>
    /// 战斗视觉场景：模组自有非 Spine 序列帧场景（AnimatedSprite2D 播放 Idle）；
    /// 场景缺失时回退占位角色（铁甲战士）的原版视觉场景，避免缺资源报错。
    /// </summary>
    public override string? CustomVisualsPath =>
        ExistsOrPlaceholder(SilksongAssetPaths.HornetCreatureVisualsScene, base.CustomVisualsPath);

    /// <summary>
    /// 战斗左下角能量计数器场景：大黄蜂专属（Pharloom 徽记能量球）；
    /// 场景缺失时回退占位角色（铁甲战士）的原版能量计数器，避免缺资源报错。
    /// </summary>
    public override string? CustomEnergyCounterPath =>
        ExistsOrPlaceholder(SilksongAssetPaths.HornetEnergyCounterScene, base.CustomEnergyCounterPath);

    /// <summary>
    /// 商人房间（商店）角色场景：模组自有非 Spine 序列帧（根节点 Node2D，AnimatedSprite2D 循环播放 relaxed_loop）。
    /// RitsuLib 会将其转换为 NMerchantCharacter 并接管动画播放；场景缺失时回退占位角色（铁甲战士）的原版商人场景。
    /// </summary>
    public override string? CustomMerchantAnimPath =>
        ExistsOrPlaceholder(SilksongAssetPaths.HornetMerchantScene, base.CustomMerchantAnimPath);

    /// <summary>
    /// 火堆休息处角色场景：模组自有非 Spine 序列帧（坐姿，AnimatedSprite2D 循环播放 relaxed_loop，
    /// 含 ControlRoot / %Hitbox / %SelectionReticle / %ThoughtBubbleLeft/Right 约定节点）。
    /// RitsuLib 会将其转换为 NRestSiteCharacter 并接管章节循环动画；场景缺失时回退占位角色（铁甲战士）的原版休息处场景。
    /// </summary>
    public override string? CustomRestSiteAnimPath =>
        ExistsOrPlaceholder(SilksongAssetPaths.HornetRestSiteScene, base.CustomRestSiteAnimPath);

    /// <summary>
    /// 选人界面背景大立绘：RitsuLib 0.6.24 支持直接传 Texture2D，会自动铺满选人背景容器。
    /// </summary>
    public override string? CustomCharacterSelectBgPath => SilksongAssetPaths.CharacterSelectBackground();

    /// <summary>选人界面底部缩略图（已解锁）。</summary>
    public override string? CustomCharacterSelectIconPath => SilksongAssetPaths.CharacterSelectIcon();

    /// <summary>
    /// 大黄蜂默认解锁且未制作未解锁缩略图，这里直接复用已解锁缩略图，避免异常情况下露出铁甲战士占位图。
    /// </summary>
    public override string? CustomCharacterSelectLockedIconPath => SilksongAssetPaths.CharacterSelectIcon();

    /// <summary>顶部状态栏/通用角色小头像贴图；缺图时回退铁甲战士占位。</summary>
    public override string? CustomIconTexturePath =>
        ExistsOrPlaceholder(SilksongAssetPaths.CharacterIcon(), base.CustomIconTexturePath);

    /// <summary>顶部状态栏实际使用的角色图标控件；缺图时回退铁甲战士占位。</summary>
    public override string? CustomIconPath =>
        ExistsOrPlaceholder(SilksongAssetPaths.CharacterIcon(), base.CustomIconPath);

    /// <summary>顶部状态栏/通用角色小头像描边贴图；缺图时回退铁甲战士占位，补图导入后自动生效。</summary>
    public override string? CustomIconOutlineTexturePath =>
        ExistsOrPlaceholder(SilksongAssetPaths.CharacterIconOutline(), base.CustomIconOutlineTexturePath);

    /// <summary>地图上的角色标记。</summary>
    public override string? CustomMapMarkerPath => SilksongAssetPaths.MapMarker();

    /// <summary>多人抢宝箱指向手势手臂贴图；缺图时回退占位角色（铁甲战士）原版手臂。</summary>
    public override string? CustomArmPointingTexturePath =>
        ExistsOrPlaceholder(SilksongAssetPaths.HornetArmPointingTexture, base.CustomArmPointingTexturePath);

    /// <summary>多人抢宝箱石头剪刀布「石头」手臂贴图；缺图时回退占位角色原版手臂。</summary>
    public override string? CustomArmRockTexturePath =>
        ExistsOrPlaceholder(SilksongAssetPaths.HornetArmRockTexture, base.CustomArmRockTexturePath);

    /// <summary>多人抢宝箱石头剪刀布「布」手臂贴图；缺图时回退占位角色原版手臂。</summary>
    public override string? CustomArmPaperTexturePath =>
        ExistsOrPlaceholder(SilksongAssetPaths.HornetArmPaperTexture, base.CustomArmPaperTexturePath);

    /// <summary>多人抢宝箱石头剪刀布「剪刀」手臂贴图；缺图时回退占位角色原版手臂。</summary>
    public override string? CustomArmScissorsTexturePath =>
        ExistsOrPlaceholder(SilksongAssetPaths.HornetArmScissorsTexture, base.CustomArmScissorsTexturePath);

    private static readonly Dictionary<string, bool> PathExistsCache = new(System.StringComparer.Ordinal);

    /// <summary>
    /// 模组自有图片已导入且存在时使用新路径，否则沿用 placeholder（铁甲战士）的原版路径，避免缺图报错。
    /// 结果按路径缓存，避免属性高频访问时反复调用 ResourceLoader.Exists。
    /// </summary>
    private static string? ExistsOrPlaceholder(string modPath, string? placeholderPath)
    {
        if (!PathExistsCache.TryGetValue(modPath, out bool exists))
        {
            exists = ResourceLoader.Exists(modPath);
            PathExistsCache[modPath] = exists;
        }

        return exists ? modPath : placeholderPath;
    }

    /// <summary>
    /// 大黄蜂定稿起步牌组（11 张）：4 张「[猎手]攻击」+ 5 张「丝幕防御」+ 1 张「[猎手]缚丝」+ 1 张「[猎手]蓄力斩」。
    /// </summary>
    protected override IEnumerable<CardModel> LocalStartingDeck
    {
        get
        {
            yield return ModelDb.Card<HornetHunterAttack>();
            yield return ModelDb.Card<HornetHunterAttack>();
            yield return ModelDb.Card<HornetHunterAttack>();
            yield return ModelDb.Card<HornetHunterAttack>();
            yield return ModelDb.Card<HornetDefend>();
            yield return ModelDb.Card<HornetDefend>();
            yield return ModelDb.Card<HornetDefend>();
            yield return ModelDb.Card<HornetDefend>();
            yield return ModelDb.Card<HornetDefend>();
            yield return ModelDb.Card<HornetHunterBind>();
            yield return ModelDb.Card<HornetHunterChargeSlash>();
        }
    }

    /// <summary>
    /// 大黄蜂初始遗物：
    /// - 默认（联机精简模式关闭）：总控【织者纺锤】+ 初始纹章【猎手纹章】。
    /// - 联机精简模式开启：额外附赠【蜕形纹章】（开局即可自由任选任意数量的 6 枚事件纹章并切换第一枚选中的纹章）。
    /// </summary>
    protected override IReadOnlyList<RelicModel> LocalStartingRelics
    {
        get
        {
            if (!SilksongModSettings.CoopLiteMode)
            {
                return
                [
                    ModelDb.Relic<WeaverSpindle>(),
                    ModelDb.Relic<HornetHunterCrest>()
                ];
            }

            return
            [
                ModelDb.Relic<WeaverSpindle>(),
                ModelDb.Relic<HornetHunterCrest>(),
                ModelDb.Relic<HornetVesticrestRelic>()
            ];
        }
    }

    /// <summary>
    /// 大黄蜂非 Spine 战斗动画状态机：
    /// - Idle 循环播放；
    /// - Dead 映射到原版 <c>death</c> 序列帧（由 <see cref="HornetCreatureVisuals"/> 在死亡触发时注册并接管后续
    ///   Death_Final / Strands 吐丝 / 纯净丝茧与破茧复活时间轴，避免 RitsuLib 的 Dead 触发器把尸体切回 Idle）；
    /// - Attack / Cast / Hit / Relaxed 等触发器安全回退到 Idle，由卡牌/受击演出直接播放独立动作。
    /// </summary>
    protected override ModAnimStateMachine? SetupCustomCombatAnimationStateMachine(Node visualsRoot, CharacterModel character)
    {
        try
        {
            return ModAnimStateMachines.StandardCue(
                visualsRoot,
                character,
                idleName: "Idle",
                deadName: HornetCreatureVisuals.DeathAnimName,
                hitName: null,
                attackName: null,
                castName: null,
                relaxedName: null);
        }
        catch (System.Exception e)
        {
            Log.Warn($"[SilksongMod] 创建大黄蜂战斗动画状态机失败，将回退到安全无动画模式：{e.Message}");
            return null;
        }
    }

    /// <summary>商店与火堆非 Spine 场景中 AnimatedSprite2D 的统一循环动画名（RitsuLib 别名列表包含 relaxed_loop）。</summary>
    private const string RelaxedLoopAnimation = "relaxed_loop";

    /// <summary>
    /// 大黄蜂商店非 Spine 动画状态机：仅需放松站立循环（relaxed_loop），
    /// 其余触发器（Relaxed / Idle / Hit 等）全部安全回退到该循环；
    /// 构建失败返回 null，由 RitsuLib 视觉提示回放（AnimatedSprite2D 自动发现）兜底。
    /// </summary>
    protected override ModAnimStateMachine? SetupCustomMerchantAnimationStateMachine(Node merchantRoot, CharacterModel character)
    {
        try
        {
            return ModAnimStateMachines.StandardMerchantCue(
                merchantRoot,
                character,
                idleName: RelaxedLoopAnimation,
                relaxedName: null);
        }
        catch (System.Exception e)
        {
            Log.Warn($"[SilksongMod] 创建大黄蜂商店动画状态机失败，将回退到视觉提示/自动播放：{e.Message}");
            return null;
        }
    }

    /// <summary>
    /// 大黄蜂火堆休息处非 Spine 动画状态机：休息处房间就绪后按章节触发 overgrowth_loop / hive_loop / glory_loop，
    /// RitsuLib 会将其统一映射为 Relaxed 触发器并进入 relaxed_loop 循环；
    /// 构建失败返回 null，由场景 AnimatedSprite2D 的 autoplay 兜底（休息处无额外 Spine 动画触发）。
    /// </summary>
    protected override ModAnimStateMachine? SetupCustomRestSiteAnimationStateMachine(Node restSiteRoot, CharacterModel character)
    {
        try
        {
            return ModAnimStateMachines.StandardRestSiteCue(
                restSiteRoot,
                character,
                idleName: RelaxedLoopAnimation,
                relaxedName: null);
        }
        catch (System.Exception e)
        {
            Log.Warn($"[SilksongMod] 创建大黄蜂休息处动画状态机失败，将回退到场景自动播放：{e.Message}");
            return null;
        }
    }

    public override List<string> GetArchitectAttackVfx()
    {
        return
        [
            "vfx/vfx_attack_blunt",
            "vfx/vfx_heavy_blunt",
            "vfx/vfx_attack_slash",
            "vfx/vfx_bloody_impact",
            "vfx/vfx_rock_shatter"
        ];
    }
}
