using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using SilksongMod.Mechanics;
using SilksongMod.Powers;

namespace SilksongMod.Cards;

/// <summary>
/// 蓝色工具「多重缚丝器」（Multibinder）：稀有，2(1) 费，能力，自身。
/// 获得 <see cref="HornetMultibinderPower"/>：每当你打出【缚丝】牌时，本次【缚丝】的执行次数 +1
/// （至多 +1，多张不叠加）；作用于格挡/回血与纹章特效、爪镜/锯齿环等执行级联动，
/// 不增加护佑钟/注丝套针等出牌级效果次数，也不额外消耗回血配额。
/// </summary>
public sealed class HornetMultibinder : HornetBlueToolCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_multibinder";

    public HornetMultibinder()
        : base(2, CardType.Power, CardRarity.Rare, TargetType.Self, AssetEntry)
    {
    }

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        HornetHoverTips.Combine(
            base.AdditionalHoverTips,
            SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null),
            HornetHoverTips.Bind(),
            HoverTipFactory.FromPower<HornetClawMirrorPower>());

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (base.Owner?.Creature == null)
        {
            return;
        }

        await PowerCmd.Apply<HornetMultibinderPower>(
            choiceContext,
            base.Owner.Creature,
            1m,
            base.Owner.Creature,
            this);
    }

    protected override void OnUpgrade()
    {
        base.EnergyCost.UpgradeBy(-1);
    }
}
