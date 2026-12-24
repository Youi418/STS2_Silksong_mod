using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Cards;
using SilksongMod.Mechanics;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 大黄蜂蓝色工具【撬赃钩】状态（<see cref="PowerType.Buff"/>、<see cref="PowerStackType.Counter"/>）：
/// - <see cref="PowerModel.Amount"/> = 每次敲出的金币数 5(10)（多张叠加累加）；
/// - 内部 Data 维护 <c>HashSet&lt;Creature&gt;</c> 记录本场战斗已被本 Power 敲过金币的敌人；
/// - <see cref="AfterDamageGiven"/>：持有者作为伤害来源，用【织针】攻击
///   （<see cref="HornetCrestRules.IsNeedleAttackCard"/>）或任意纹章【蓄力斩】
///   （<see cref="HornetCrestChargeSlashCard"/>）命中敌人（<c>result.TotalDamage &gt; 0</c>）时，
///   若该敌人尚未被记录，则标记并立即调用 <see cref="PlayerCmd.GainGold"/> 获得等同于 Amount 的金币。
/// </summary>
public sealed class HornetSnitchPickPower : ModPowerTemplate
{
    private sealed class Data
    {
        /// <summary>本场战斗已被本 Power 敲过金币的敌人（引用判等）。</summary>
        public readonly HashSet<Creature> RewardedEnemies = new(ReferenceEqualityComparer.Instance);
    }

    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetSnitchPickPowerIcon(),
            SilksongAssetPaths.VanillaHornetSnitchPickPowerIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetSnitchPickPowerIcon(),
            SilksongAssetPaths.VanillaHornetSnitchPickPowerIconPlaceholder));

    protected override object InitInternalData()
    {
        return new Data();
    }

    public override async Task AfterDamageGiven(
        PlayerChoiceContext choiceContext,
        Creature? dealer,
        DamageResult result,
        ValueProp props,
        Creature target,
        CardModel? cardSource)
    {
        Creature? owner = base.Owner;
        if (owner == null
            || owner.IsDead
            || Amount <= 0
            || !ReferenceEquals(dealer, owner)
            || result == null
            || target == null
            || target.Side == owner.Side
            || result.TotalDamage <= 0
            || cardSource == null
            || !cardSource.IsMutable)
        {
            return;
        }

        Player? player = owner.Player;
        if (player == null || cardSource.Owner != player)
        {
            return;
        }

        bool isNeedleAttack = HornetCrestRules.IsNeedleAttackCard(cardSource);
        bool isChargeSlash = cardSource is HornetCrestChargeSlashCard;
        if (!isNeedleAttack && !isChargeSlash)
        {
            return;
        }

        Data data = GetInternalData<Data>();
        if (!data.RewardedEnemies.Add(target))
        {
            return;
        }

        Flash();
        await PlayerCmd.GainGold(Amount, player);
    }
}
