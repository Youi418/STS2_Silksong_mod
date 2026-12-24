using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Commands.Builders;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 大黄蜂蓝色工具【花芯囊】衍生的负面状态【花毒】（<see cref="PowerType.Debuff"/>、
/// <see cref="PowerStackType.Counter"/>）：
/// - 常规结算：与原版 <see cref="PoisonPower"/> 完全一致——在持有者所在方回合开始时
///   （<see cref="AfterSideTurnStart"/> 且参与者包含持有者）造成等于层数的
///   <see cref="ValueProp.Unpowered"/> | <see cref="ValueProp.Unblockable"/> 穿盾毒伤，随后层数 -1；
///   兼容原版 <see cref="AccelerantPower"/> 触发次数倍率；
/// - 额外机制：持有者准备出手攻击时（<see cref="BeforeAttack"/>，<see cref="AttackCommand.Attacker"/> 为持有者，
///   且为敌方）先额外承受一次等于当前层数的同口径毒伤；该次提前结算**不额外衰减层数**，
///   且每个敌方回合最多提前结算 1 次（在敌方回合开始时复位），避免一回合瞬间掉光层数。
/// </summary>
public sealed class HornetPollipPoisonPower : ModPowerTemplate
{
    private sealed class Data
    {
        /// <summary>本敌方回合是否已触发过「出手前提前结算」。</summary>
        public bool ExtraTriggeredThisTurn;
    }

    public override PowerType Type => PowerType.Debuff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetPollipPoisonPowerIcon(),
            SilksongAssetPaths.VanillaHornetPollipPoisonPowerIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetPollipPoisonPowerIcon(),
            SilksongAssetPaths.VanillaHornetPollipPoisonPowerIconPlaceholder));

    protected override object InitInternalData()
    {
        return new Data();
    }

    /// <summary>与原版 PoisonPower 相同的触发次数（默认为 1，受对方持有的 AccelerantPower 增加）。</summary>
    private int TriggerCount
    {
        get
        {
            Creature? owner = base.Owner;
            ICombatState? combatState = owner?.CombatState;
            if (owner == null || combatState == null)
            {
                return 0;
            }

            IEnumerable<Creature> source = combatState.GetOpponentsOf(owner).Where(c => c.IsAlive);
            return System.Math.Min(Amount, 1 + source.Sum(a => a.GetPowerAmount<AccelerantPower>()));
        }
    }

    /// <summary>
    /// 持有者所在方回合开始：先复位本回合提前结算标记，再按原版 PoisonPower 结算毒伤并衰减 1 层。
    /// </summary>
    public override async Task AfterSideTurnStart(
        CombatSide side,
        IReadOnlyList<Creature> participants,
        ICombatState combatState)
    {
        Creature? owner = base.Owner;
        if (owner == null || participants == null || !ContainsCreature(participants, owner))
        {
            return;
        }

        if (owner.Side == CombatSide.Enemy)
        {
            GetInternalData<Data>().ExtraTriggeredThisTurn = false;
        }

        await TriggerAsync();
    }

    private async Task TriggerAsync()
    {
        int iterations = TriggerCount;
        for (int i = 0; i < iterations; i++)
        {
            Creature? owner = base.Owner;
            if (owner == null || owner.IsDead)
            {
                break;
            }

            await CreatureCmd.Damage(
                new ThrowingPlayerChoiceContext(),
                owner,
                Amount,
                ValueProp.Unblockable | ValueProp.Unpowered,
                null,
                null);

            if (owner.IsAlive)
            {
                await PowerCmd.Decrement(this);
            }
            else
            {
                await Cmd.CustomScaledWait(0.1f, 0.25f);
                break;
            }
        }
    }

    /// <summary>
    /// 敌人准备出手攻击时（攻击指令执行前）提前额外结算 1 次等于当前层数的毒伤，不额外衰减层数。
    /// </summary>
    public override async Task BeforeAttack(AttackCommand command)
    {
        Creature? owner = base.Owner;
        if (owner == null
            || owner.IsDead
            || owner.Side != CombatSide.Enemy
            || command == null
            || !ReferenceEquals(command.Attacker, owner))
        {
            return;
        }

        Data data = GetInternalData<Data>();
        if (data.ExtraTriggeredThisTurn)
        {
            return;
        }

        int layers = Amount;
        if (layers <= 0)
        {
            return;
        }

        data.ExtraTriggeredThisTurn = true;
        await CreatureCmd.Damage(
            new ThrowingPlayerChoiceContext(),
            owner,
            layers,
            ValueProp.Unblockable | ValueProp.Unpowered,
            null,
            null);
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
