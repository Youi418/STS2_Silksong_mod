using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Cards;
using SilksongMod.Mechanics;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 大黄蜂【收割者缚丝】状态（Buff / Counter），跨回合保留剩余层数（每层 = 接下来 1 张【织针】攻击牌的增益）：
/// 1. 伤害 +4：<see cref="ModifyDamageAdditive"/> 仅对带【织针】标签的攻击牌生效；
/// 2. 每张【织针】攻击牌命中敌方时（<see cref="AfterDamageGiven"/>）仅登记本张牌已命中，
///    统一在整张牌结算完后的 <see cref="AfterCardPlayed"/> 至多往手牌置入 1 张【灵丝球】并扣减 1 层；
/// 3. 非【织针】攻击牌（红工具 / 灵丝技能 / 中立攻击 / 任意蓄力斩）不吃 +4、不产球、不扣层；
///    溅射等无 cardSource 伤害天然被过滤，避免多段或溅射爆球/爆层。
/// </summary>
public sealed class HornetReaperBindPower : ModPowerTemplate
{
    private const decimal AttackDamageBonus = 4m;

    private sealed class Data
    {
        /// <summary>当前正在结算的【织针】攻击牌是否已命中敌方（每张牌仅置位，不重复产球）。</summary>
        public CardModel? HitNeedleCard;
    }

    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetReaperBindPowerIcon(),
            SilksongAssetPaths.VanillaHornetReaperBindPowerIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetReaperBindPowerIcon(),
            SilksongAssetPaths.VanillaHornetReaperBindPowerIconPlaceholder));

    public override LocString Description =>
        !base.IsMutable || base.Owner == null
            ? new LocString("powers", base.Id.Entry + ".preview")
            : base.Description;

    protected override object InitInternalData()
    {
        return new Data();
    }

    /// <summary>仅带【织针】标签且归属持有者的攻击牌。</summary>
    private static bool IsNeedleAttack(CardModel? card, Player? owner)
    {
        return card != null
               && owner != null
               && card.Owner == owner
               && card.Type == CardType.Attack
               && SilkKeywords.IsHornetNeedle(card);
    }

    /// <summary>【织针】攻击牌伤害 +4；非【织针】攻击牌不生效。</summary>
    public override decimal ModifyDamageAdditive(
        Creature? target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        CardPlay? cardPlay)
    {
        if (base.Owner == null
            || Amount <= 0
            || dealer != base.Owner
            || !props.IsPoweredAttack())
        {
            return 0m;
        }

        Player? player = base.Owner.Player;
        if (!IsNeedleAttack(cardSource, player))
        {
            return 0m;
        }

        return AttackDamageBonus;
    }

    /// <summary>仅登记本张【织针】攻击牌已命中敌方；实际产球与扣层统一在 <see cref="AfterCardPlayed"/> 结算。</summary>
    public override Task AfterDamageGiven(
        PlayerChoiceContext choiceContext,
        Creature? dealer,
        DamageResult result,
        ValueProp props,
        Creature target,
        CardModel? cardSource)
    {
        if (base.Owner == null
            || Amount <= 0
            || dealer != base.Owner
            || target == null
            || target.Side == base.Owner.Side
            || result == null
            || result.TotalDamage <= 0)
        {
            return Task.CompletedTask;
        }

        Player? player = base.Owner.Player;
        if (!IsNeedleAttack(cardSource, player))
        {
            return Task.CompletedTask;
        }

        GetInternalData<Data>().HitNeedleCard = cardSource;
        return Task.CompletedTask;
    }

    /// <summary>
    /// 整张【织针】攻击牌结算完毕后统一处理：若本张牌命中过敌方则至多置入 1 张【灵丝球】，
    /// 随后扣减 1 层（归零自动移除）。非【织针】牌直接忽略。
    /// </summary>
    public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (base.Owner == null
            || Amount <= 0
            || cardPlay?.Card == null
            || cardPlay.Player != base.Owner.Player)
        {
            return;
        }

        Player? player = base.Owner.Player;
        if (player == null || !IsNeedleAttack(cardPlay.Card, player))
        {
            return;
        }

        Data data = GetInternalData<Data>();
        if (ReferenceEquals(data.HitNeedleCard, cardPlay.Card))
        {
            data.HitNeedleCard = null;
            await AddSilkOrbToHandAsync(player);
        }

        await PowerCmd.Decrement(this);
    }

    /// <summary>在战斗手牌中生成 1 张【灵丝球】（手牌已满时由引擎默认送入弃牌堆）。</summary>
    public static async Task AddSilkOrbToHandAsync(Player player)
    {
        if (player?.Creature == null || !CombatManager.Instance.IsInProgress)
        {
            return;
        }

        ICombatState? combatState = player.Creature.CombatState;
        if (combatState == null)
        {
            return;
        }

        HornetSilkOrb orb = combatState.CreateCard<HornetSilkOrb>(player);
        await CardPileCmd.AddGeneratedCardToCombat(orb, PileType.Hand, player);
    }
}
