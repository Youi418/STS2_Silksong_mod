using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using SilksongMod.Mechanics;
using SilksongMod.Powers;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Cards;

/// <summary>
/// 通用基底牌「遥观仪」：稀有，1 费，能力，自身；
/// 打出后获得 <see cref="HornetFarsightPower"/>（按普通版/升级版分别计数、多张各自独立判定）：
/// 每场战斗结束后独立判定两次，分别追加 1 次卡牌奖励与 1 次金钱奖励；升级版概率升至 50% 且必得其一。
/// </summary>
public sealed class HornetFarsight : ModCardTemplate
{
    private const string AssetEntry = "silksong_mod_card_hornet_farsight";

    public HornetFarsight()
        : base(1, CardType.Power, CardRarity.Rare, TargetType.Self, true)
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

        await HornetFarsightPower.ApplyFarsightAsync(
            choiceContext,
            base.Owner.Creature,
            base.IsUpgraded,
            this);
    }

    protected override void OnUpgrade()
    {
        // 升级效果（概率升至 50% 且必得其一）在打出时由 HornetFarsightPower.ApplyFarsightAsync 按 IsUpgraded 记录。
    }
}
