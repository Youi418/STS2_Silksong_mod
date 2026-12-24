using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Audio;
using SilksongMod.Vfx;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 大黄蜂红色工具【盐爆弹】衍生的负面状态【盐蚀】（<see cref="PowerType.Debuff"/>、<see cref="PowerStackType.Counter"/>）：
/// - 永不衰减，可无限叠加，层数即每次结算伤害；
/// - 在大黄蜂回合结束时（<see cref="AfterSideTurnEnd"/>，<c>side == CombatSide.Player</c>，与
///   <see cref="HornetStingShardPower"/> 同一节点，早于敌方出手），对持有者造成等于当前层数的伤害
///   （<see cref="ValueProp.Unpowered"/>，正常与格挡结算），不减少也不移除层数；
/// - 结算时播放 tool_salt_burst.ogg 与 dust_bomb_explode 盐雾爆裂表现（纯表现层）。
/// </summary>
public sealed class HornetSaltErosionPower : ModPowerTemplate
{
    /// <summary>层数永不衰减。</summary>
    public const bool DecaysEachTurn = false;

    public override PowerType Type => PowerType.Debuff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetSaltErosionPowerIcon(),
            SilksongAssetPaths.VanillaHornetSaltErosionPowerIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetSaltErosionPowerIcon(),
            SilksongAssetPaths.VanillaHornetSaltErosionPowerIconPlaceholder));

    /// <summary>
    /// 玩家回合结束时（敌方出手前）对持有者造成等于当前层数的伤害，不减少/不移除层数。
    /// </summary>
    public override async Task AfterSideTurnEnd(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (side != CombatSide.Player)
        {
            return;
        }

        Creature? owner = base.Owner;
        if (owner == null || owner.IsDead)
        {
            return;
        }

        int layers = Amount;
        if (layers <= 0)
        {
            return;
        }

        HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.ToolSaltBurstSfx);
        Vector2? center = HornetCombatVfx.GetCreatureCenter(owner);
        if (center.HasValue)
        {
            HornetCombatVfx.PlayToolDustBombExplode(center.Value, scale: 0.9f);
        }

        await CreatureCmd.Damage(
            choiceContext,
            owner,
            layers,
            ValueProp.Unpowered,
            base.Applier,
            null,
            null);
        await HornetPollipPouchPower.TryApplyFromSourceAsync(choiceContext, base.Applier, owner, cardSource: null);
    }
}
