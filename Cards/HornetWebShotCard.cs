using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.HoverTips;
using SilksongMod.Assets;
using SilksongMod.Audio;
using SilksongMod.Characters;
using SilksongMod.Mechanics;
using SilksongMod.Powers;
using SilksongMod.Vfx;
using STS2RitsuLib.Combat.SecondaryResources;

namespace SilksongMod.Cards;

/// <summary>
/// 大黄蜂（Hornet）红色工具「丝弹」三形态统一抽象基类：
/// - 继承 <see cref="HornetRedToolCard"/>（红槽【织入】、弹药 / 空匣、洗牌装填、建筑师补弹、不吃力量等全部机制）；
/// - 通过 RitsuLib 次级资源消耗接口固定配置 1 点灵丝（红工具不入白槽，不享受白槽织入减费）；
///   编织者丝弹改为 2 费 / X 丝（无固定灵丝费用，不设置 SecondaryCosts）；
/// - 统一附加【灵丝】悬停提示（严格使用 <c>base.IsMutable ? base.Owner : null</c> 守卫）；
/// - 严格按 tool_attacks.json 拆分两套本体动作：
///   编织者丝弹 = webshot_fire_weaver（9 帧 @15 FPS = 0.60s，0.44s 开火，含 0.44s 蓄力）；
///   熔炉之女 / 建筑师丝弹 = webshot_fire_quick（3 帧 @12 FPS = 0.25s，0.08s 极快 1 帧举枪速射）；
/// - 枪身/枪口层统一走 HornetCreatureVisuals 的 WeaponVfx 节点（与本体同画布 381×249，像素级锁定），
///   不再在世界坐标手动叠枪身；
/// - 三形态子弹、编织者蓄力环、符文闪光与磁轨光束起点全部统一使用 GetWebShotMuzzleOrigin(owner.Creature)；
/// - 三形态共用开火枪声 tool_webshot_fire.ogg，均在各自开火瞬间播放。
/// </summary>
public abstract class HornetWebShotCard : HornetRedToolCard
{
    /// <summary>熔炉之女 / 建筑师丝弹固定消耗 1 点灵丝；编织者丝弹重写为 0（X 丝）。</summary>
    public const int WebShotSilkCost = 1;

    /// <summary>本形态的固定灵丝费用（0 表示无固定费用，如编织者丝弹的 X 丝）。</summary>
    public virtual int FixedSilkCost => WebShotSilkCost;

    /// <summary>编织者丝弹 7 帧蓄力至开火瞬间的延迟（0.44s）。</summary>
    protected const float WebShotWeaverFireDelay = 0.44f;

    /// <summary>熔炉之女 / 建筑师丝弹 1 帧速射延迟（0.08s）。</summary>
    protected const float WebShotQuickFireDelay = 0.08f;

    /// <summary>WeaponVfx 枪口光效帧率（12 FPS）。</summary>
    protected const float WebShotMuzzleFps = 12f;

    /// <summary>WeaponVfx 编织者蓄力枪身帧率（16 FPS）。</summary>
    protected const float WebShotAnticGunFps = 16f;

    /// <summary>编织者蓄力枪身层（381×249，与本体 webshot_fire_weaver 同画布）。</summary>
    protected const string WebShotAnticGunWeaverAnimName = "webshot_antic_gun_weaver";

    /// <summary>编织者枪口开火层（381×249）。</summary>
    protected const string WebShotMuzzleWeaverAnimName = "webshot_muzzle_weaver";

    /// <summary>熔炉之女枪口开火层（381×249）。</summary>
    protected const string WebShotMuzzleForgeAnimName = "webshot_muzzle_forge";

    /// <summary>建筑师枪口开火层（381×249）。</summary>
    protected const string WebShotMuzzleArchitectAnimName = "webshot_muzzle_architect";

    /// <summary>
    /// 精确解析丝弹枪口世界坐标：
    /// 优先取 HornetCreatureVisuals 节点 ToGlobal(new Vector2(40f, -130f))（与弹药/光束发射点像素级锁定，
    /// 对应大黄蜂本地真实枪口约 (+37.2, -130.1)）；无法取得节点时回退到受击中心 center + (40, -1)。
    /// </summary>
    protected static Vector2? GetWebShotMuzzleOrigin(Creature? owner)
    {
        HornetCreatureVisuals? visuals = HornetCreatureVisuals.TryGetForCreature(owner);
        if (visuals != null && GodotObject.IsInstanceValid(visuals))
        {
            return visuals.ToGlobal(new Vector2(40f, -130f));
        }

        Vector2? center = HornetCombatVfx.GetCreatureCenter(owner);
        return center.HasValue ? center.Value + new Vector2(40f, -1f) : null;
    }

    protected HornetWebShotCard(
        int cost,
        CardRarity rarity,
        TargetType target,
        string assetEntry,
        int? secondarySilkCost = WebShotSilkCost)
        : base(cost, CardType.Attack, rarity, target, assetEntry)
    {
        // 附加卡牌第二费用（固定灵丝）：由 RitsuLib 统一接入 CanPlay / SpendResources / 卡面角标 / 联机历史；
        // 编织者丝弹传 null（X 丝由 OnPlay 手动读取并消耗当前全部灵丝）。
        if (secondarySilkCost.HasValue)
        {
            this.SecondaryCosts().Set(SilkResource.Id, secondarySilkCost.Value);
        }
    }

    /// <summary>
    /// 【速射索】重放轮次（PlayIndex &gt; 0）：固定灵丝费用的丝弹由 RitsuLib 仅在首轮扣 1 丝，
    /// 重放轮次在此额外扣第 2 次丝（编织者丝弹无固定费用且按实际余额结算，不调用本方法）。
    /// </summary>
    protected async Task SpendFixedSilkOnReplayAsync(CardPlay cardPlay)
    {
        if (cardPlay == null || cardPlay.PlayIndex <= 0 || FixedSilkCost <= 0)
        {
            return;
        }

        var owner = base.Owner;
        if (owner == null || owner.Creature == null || owner.Creature.IsDead)
        {
            return;
        }

        // 【借我点丝】免耗期间固定灵丝费用视为 0，重放轮次不再额外扣丝。
        if (HornetFreeSilkPower.IsActiveFor(owner.Creature))
        {
            return;
        }

        await SilkResource.SpendSilk(owner, FixedSilkCost, this);
    }

    protected override IEnumerable<IHoverTip> ExtraRedToolHoverTips =>
        HornetHoverTips.Combine(
            SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null));

    /// <summary>播放编织者丝弹本体 webshot_fire_weaver（15 FPS）+ WeaponVfx 蓄力枪身层 webshot_antic_gun_weaver（16 FPS）。</summary>
    protected void PlayWebShotWeaverAnimation()
    {
        var owner = base.Owner;
        if (owner == null)
        {
            return;
        }

        HornetCreatureVisuals.TryPlayForCreatureWithWeaponVfx(
            owner.Creature,
            WebShotWeaverAnimName,
            WebShotWeaverFps,
            WebShotAnticGunWeaverAnimName,
            WebShotAnticGunFps);
    }

    /// <summary>播放熔炉之女 / 建筑师丝弹 1 帧举枪速射本体动作 webshot_fire_quick（12 FPS，不含音效与枪口层）。</summary>
    protected void PlayWebShotQuickAnimation()
    {
        var owner = base.Owner;
        if (owner == null)
        {
            return;
        }

        HornetCreatureVisuals.TryPlayForCreature(
            owner.Creature,
            WebShotQuickAnimName,
            vfxName: null,
            sfxPath: null,
            fps: WebShotQuickFps);
    }

    /// <summary>在开火瞬间切换 WeaponVfx 枪口层（如 webshot_muzzle_weaver / forge / architect，12 FPS）。</summary>
    protected void PlayWebShotWeaponLayer(string weaponAnimName, float fps = WebShotMuzzleFps)
    {
        var owner = base.Owner;
        if (owner == null)
        {
            return;
        }

        HornetCreatureVisuals.TryPlayWeaponVfxForCreature(owner.Creature, weaponAnimName, fps);
    }

    /// <summary>播放编织者丝弹 0.00s 蓄力音效（tool_webshot_weaver_antic.ogg）。</summary>
    protected static void PlayWebShotWeaverAnticSfx()
    {
        HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.ToolWebshotWeaverAnticSfx);
    }

    /// <summary>播放三形态共用的开火枪声（在各自开火瞬间调用）。</summary>
    protected static void PlayWebShotFireSfx()
    {
        HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.ToolWebshotFireSfx);
    }
}
