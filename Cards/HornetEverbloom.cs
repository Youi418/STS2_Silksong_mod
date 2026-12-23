using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using SilksongMod.Mechanics;
using SilksongMod.Powers;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Cards;

/// <summary>
/// 通用基底牌「永绽花」：3 费，能力，自身，先古之民专属（<see cref="CardRarity.Ancient"/>）。
/// - 反编译源码核实：原版先古专属牌均使用 <c>CardRarity.Ancient</c>；常规奖励生成（<c>CardFactory.CreateForReward</c>）
///   与商店生成链（<c>GetNextAllowedRarity</c> 仅回绕 Common/Uncommon/Rare）以及战斗内生成（<c>FilterForCombat</c>）
///   都会自动排除 Ancient 卡，不会污染常规奖励池；先古之民遗物「尘封古籍」（<c>DustyTome</c>）会从角色卡池的
///   Ancient 稀有度中随机授予，本牌即通过该原版机制获取；
/// - 打出后获得 <see cref="HornetEverbloomPower"/>：本场战斗免疫全部负面状态；
/// - 升级：<c>AddKeyword(CardKeyword.Innate)</c> + <c>AddKeyword(CardKeyword.Retain)</c>
///   （原版存在能力牌升级加 Innate 的范例，两关键词在 CombatManager 起手抽牌与 ShouldRetainThisTurn 中互不冲突）。
/// </summary>
public sealed class HornetEverbloom : ModCardTemplate
{
    private const string AssetEntry = "silksong_mod_card_hornet_everbloom";

    public HornetEverbloom()
        : base(3, CardType.Power, CardRarity.Ancient, TargetType.Self, true)
    {
    }

    public override CardAssetProfile AssetProfile => HornetCardAssets.ProfileFor(AssetEntry);

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (base.Owner == null)
        {
            return;
        }

        await PowerCmd.Apply<HornetEverbloomPower>(
            choiceContext,
            base.Owner.Creature,
            1m,
            base.Owner.Creature,
            this);
    }

    protected override void OnUpgrade()
    {
        AddKeyword(CardKeyword.Innate);
        AddKeyword(CardKeyword.Retain);
    }
}
