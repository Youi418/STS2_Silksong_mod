using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Cards;
using SilksongMod.Mechanics;
using SilksongMod.Vfx;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 大黄蜂蓝色工具【花芯囊】状态（<see cref="PowerType.Buff"/>、<see cref="PowerStackType.Counter"/>）：
/// - <see cref="PowerModel.Amount"/> = 每次触发施加的原版【中毒】（<see cref="PoisonPower"/>）层数（2(3)，多张叠加累加）；
/// - 所有红色工具造成伤害时（直接攻击、<see cref="HornetTrueDamageRules"/> 强制真实伤害，
///   以及蜇刺碎片 / 钉刺 / 盐蚀 / 陷阱设置器 / 齿轮蜂等衍生伤害），额外对目标施加等于层数的
///   <see cref="PoisonPower"/>，并在目标中心迸发短促紫毒微雾；
/// - 持有期间自动触发卡面 / 投射物 / 齿轮蜂紫毒染色（纯表现层）。
/// </summary>
public sealed class HornetPollipPouchPower : ModPowerTemplate
{
    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetPollipPouchPowerIcon(),
            SilksongAssetPaths.VanillaHornetPollipPouchPowerIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetPollipPouchPowerIcon(),
            SilksongAssetPaths.VanillaHornetPollipPouchPowerIconPlaceholder));

    public override LocString Description =>
        !base.IsMutable || base.Owner == null
            ? new LocString("powers", base.Id.Entry + ".preview")
            : base.Description;

    /// <summary>指定生物当前是否持有生效中的【花芯囊】。</summary>
    public static bool IsActiveFor(Creature? creature)
    {
        return creature != null
               && !creature.IsDead
               && creature.GetPower<HornetPollipPouchPower>() is { Amount: > 0 };
    }

    /// <summary>
    /// 红色工具直接攻击伤害结算后（cardSource 为 <see cref="HornetRedToolCard"/> 且实际造成伤害）：
    /// 额外对受击目标施加原版【中毒】。
    /// </summary>
    public override async Task AfterDamageReceived(
        PlayerChoiceContext choiceContext,
        Creature target,
        DamageResult result,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource)
    {
        if (base.Owner == null
            || base.Owner.IsDead
            || Amount <= 0
            || target == null
            || target.IsDead
            || target.Side == base.Owner.Side
            || result == null
            || result.TotalDamage <= 0
            || cardSource is not HornetRedToolCard redTool
            || !redTool.IsMutable
            || redTool.Owner != base.Owner.Player)
        {
            return;
        }

        await ApplyPollipToTargetAsync(choiceContext, base.Owner, target, cardSource);
    }

    /// <summary>施加时刷新手牌红工具卡面与齿轮蜂紫毒染色。</summary>
    public override Task AfterApplied(Creature? applier, CardModel? cardSource)
    {
        RefreshPollipVisuals(base.Owner);
        return Task.CompletedTask;
    }

    /// <summary>移除时恢复手牌红工具卡面与齿轮蜂原色。</summary>
    public override Task AfterRemoved(Creature oldOwner)
    {
        RefreshPollipVisuals(oldOwner);
        return Task.CompletedTask;
    }

    /// <summary>齿轮蜂命中联动事件处理：按持有者当前【花芯囊】层数对目标施加原版【中毒】。</summary>
    public static Task HandleCogflyDamagedEnemyAsync(
        PlayerChoiceContext choiceContext,
        Creature target,
        Creature owner,
        int damage)
    {
        return TryApplyFromSourceAsync(choiceContext, owner, target, null);
    }

    /// <summary>
    /// 统一入口：当 <paramref name="sourceHornet"/> 持有【花芯囊】时，对目标额外施加原版【中毒】并播放紫毒微雾。
    /// 供红色工具衍生伤害（蜇刺碎片 / 钉刺 / 盐蚀 / 陷阱 / 齿轮蜂）在各自伤害结算后调用。
    /// </summary>
    public static async Task TryApplyFromSourceAsync(
        PlayerChoiceContext choiceContext,
        Creature? sourceHornet,
        Creature? target,
        CardModel? cardSource = null)
    {
        if (sourceHornet == null
            || sourceHornet.IsDead
            || target == null
            || target.IsDead
            || target.Side == sourceHornet.Side)
        {
            return;
        }

        HornetPollipPouchPower? power = sourceHornet.GetPower<HornetPollipPouchPower>();
        if (power == null || power.Amount <= 0)
        {
            return;
        }

        await ApplyPollipToTargetAsync(choiceContext, sourceHornet, target, cardSource, power.Amount);
    }

    private static async Task ApplyPollipToTargetAsync(
        PlayerChoiceContext choiceContext,
        Creature sourceHornet,
        Creature target,
        CardModel? cardSource,
        int? layersOverride = null)
    {
        if (sourceHornet.IsDead || target.IsDead || !target.CanReceivePowers)
        {
            return;
        }

        HornetPollipPouchPower? power = sourceHornet.GetPower<HornetPollipPouchPower>();
        int layers = layersOverride ?? power?.Amount ?? 0;
        if (power == null || layers <= 0)
        {
            return;
        }

        PoisonPower? applied = await PowerCmd.Apply<PoisonPower>(
            choiceContext,
            target,
            layers,
            sourceHornet,
            cardSource);
        if (applied == null)
        {
            return;
        }

        Vector2? center = HornetCombatVfx.GetCreatureCenter(target);
        if (center.HasValue)
        {
            HornetCombatVfx.PlayPollipMistBurst(center.Value);
        }
    }

    private static void RefreshPollipVisuals(Creature? owner)
    {
        if (owner == null)
        {
            return;
        }

        HornetCogflyManager.RefreshPollipTints(owner.Player);
        SilksongMod.Patches.HornetCardVisuals.RefreshPollipTintsForPlayer(owner.Player);
    }
}
