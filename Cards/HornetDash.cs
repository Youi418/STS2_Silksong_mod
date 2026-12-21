using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Cards;

/// <summary>
/// 初始牌「冲刺」（阶段二占位版）：
/// 1 费技能，当前阶段仅以「抽 1 张牌」作为无副作用占位动作。
/// TODO（后续阶段）：
/// - 六身位移动：身位变化 1（空中状态下额外 +1 即变化 2，且因携带【滞空】不落地）；
/// - 非空中状态打出后，将手牌中的「攻击」原地替换为「冲刺攻击」（两者共用 1 个手牌位）；
///   若下一张打出的牌不是「冲刺攻击」，立刻替换回「攻击」；
/// - 猎手「冲刺攻击」：1 费，织针攻击，造成 6 点伤害（回 1 丝），打出后进入空中状态；
/// - 【滞空】关键词。
/// </summary>
public sealed class HornetDash : ModCardTemplate
{
    private const string AssetEntry = "silksong_mod_card_hornet_dash";

    public HornetDash()
        : base(1, CardType.Skill, CardRarity.Basic, TargetType.Self, true)
    {
    }

    public override CardAssetProfile AssetProfile => HornetCardAssets.ProfileFor(AssetEntry);

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new CardsVar(1)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        // 占位效果：抽 1 张牌（后续阶段替换为六身位移动与「冲刺攻击」替换逻辑）。
        await CardPileCmd.Draw(choiceContext, base.DynamicVars.Cards.BaseValue, base.Owner);
    }
}
