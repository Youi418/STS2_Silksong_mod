using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Mechanics;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 大黄蜂蓝色工具【织光仪】状态（<see cref="PowerType.Buff"/>、<see cref="PowerStackType.Counter"/>）：
/// - <see cref="PowerModel.Amount"/> = 每回合开始时额外获得的灵丝 2(3)（多张叠加累加）；
/// - 内部 Data 记录每累计消耗 3 点灵丝获得的格挡 4(6)（多张叠加累加）与已消耗累计余数；
/// - 每回合开始（<see cref="BeforeSideTurnStart"/>，玩家方且持有者参与）额外获得 Amount 点灵丝；
/// - 监听 RitsuLib 次级资源实际支付（由 <see cref="Relics.WeaverSpindle"/> 的
///   <c>AfterSecondaryResourceSpent</c> 转发）：每累计消耗满 3 点灵丝立即获得一次格挡，
///   单次消耗 6 点灵丝会立即触发 2 次格挡，余数保留供后续累计。
/// </summary>
public sealed class HornetWeavelightPower : ModPowerTemplate
{
    private sealed class Data
    {
        /// <summary>每累计消耗 3 点灵丝获得的格挡（多张叠加累加）。</summary>
        public decimal BlockPerThree;

        /// <summary>已消耗但尚未满 3 点的余数。</summary>
        public int SpentRemainder;
    }

    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetWeavelightPowerIcon(),
            SilksongAssetPaths.VanillaHornetWeavelightPowerIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetWeavelightPowerIcon(),
            SilksongAssetPaths.VanillaHornetWeavelightPowerIconPlaceholder));

    protected override object InitInternalData()
    {
        return new Data();
    }

    /// <summary>每累计消耗 3 点灵丝获得的格挡（规范实例返回 0）。</summary>
    public decimal BlockPerThree => base.IsMutable ? GetInternalData<Data>().BlockPerThree : 0m;

    /// <summary>动态描述：每回合获得灵丝（{Amount}）与每消耗 3 丝获得格挡（{Block}）。</summary>
    public override LocString Description
    {
        get
        {
            LocString description = new("powers", base.Id.Entry + ".description");
            description.Add("Block", (int)BlockPerThree);
            return description;
        }
    }

    /// <summary>叠加一层【织光仪】并累加其每 3 丝格挡值。</summary>
    public static async Task ApplyWeavelightAsync(
        PlayerChoiceContext choiceContext,
        Creature target,
        decimal gainPerTurn,
        decimal blockPerThree,
        CardModel? cardSource)
    {
        if (target == null || target.IsDead || gainPerTurn <= 0m)
        {
            return;
        }

        HornetWeavelightPower? power = await PowerCmd.Apply<HornetWeavelightPower>(
            choiceContext,
            target,
            gainPerTurn,
            target,
            cardSource);
        if (power == null)
        {
            return;
        }

        power.GetInternalData<Data>().BlockPerThree += System.Math.Max(0m, blockPerThree);
    }

    /// <summary>玩家回合开始时额外获得等同于层数的灵丝。</summary>
    public override async Task BeforeSideTurnStart(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IReadOnlyList<Creature> participants,
        ICombatState combatState)
    {
        if (side != CombatSide.Player
            || base.Owner == null
            || base.Owner.IsDead
            || participants == null
            || !ContainsCreature(participants, base.Owner)
            || Amount <= 0)
        {
            return;
        }

        Player? player = base.Owner.Player;
        if (player == null)
        {
            return;
        }

        await SilkResource.GainSilk(player, Amount, this);
    }

    /// <summary>
    /// 次级资源实际支付后由 <see cref="Relics.WeaverSpindle"/> 转发：累计消耗满 3 点立即结算格挡。
    /// </summary>
    public static async Task OnSilkSpentAsync(Player? player, int amount, AbstractModel? source)
    {
        Creature? owner = player?.Creature;
        if (owner == null || owner.IsDead || amount <= 0)
        {
            return;
        }

        HornetWeavelightPower? power = owner.GetPower<HornetWeavelightPower>();
        if (power == null || power.Amount <= 0)
        {
            return;
        }

        Data data = power.GetInternalData<Data>();
        if (data.BlockPerThree <= 0m)
        {
            return;
        }

        data.SpentRemainder += amount;
        int triggerCount = data.SpentRemainder / 3;
        if (triggerCount <= 0)
        {
            return;
        }

        data.SpentRemainder %= 3;
        decimal blockPerTrigger = data.BlockPerThree;
        for (int i = 0; i < triggerCount; i++)
        {
            if (owner.IsDead)
            {
                break;
            }

            await CreatureCmd.GainBlock(owner, blockPerTrigger, ValueProp.Unpowered, null, fast: true);
        }
    }

    private static bool ContainsCreature(IReadOnlyList<Creature> participants, Creature target)
    {
        for (int i = 0; i < participants.Count; i++)
        {
            if (ReferenceEquals(participants[i], target))
            {
                return true;
            }
        }

        return false;
    }
}
