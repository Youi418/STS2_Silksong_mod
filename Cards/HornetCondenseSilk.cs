using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using SilksongMod.Mechanics;
using STS2RitsuLib.Combat.SecondaryResources;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Cards;

/// <summary>
/// 通用基底技能牌「凝丝化能」（Condense Silk）：罕见，0 费 / 4(3) 灵丝，技能，自身，无消耗。
/// 消耗灵丝换取 2 点能量；不实现 <see cref="IHornetSlotCard"/>、不带【织针】标签。
/// 【借我点丝】生效时可在 0 灵丝下免费打出。
/// </summary>
public sealed class HornetCondenseSilk : ModCardTemplate
{
    private const string AssetEntry = "silksong_mod_card_hornet_condense_silk";
    private const int BaseSilkCost = 4;
    private const int UpgradedSilkCost = 3;
    private const decimal EnergyGain = 2m;

    public HornetCondenseSilk()
        : base(0, CardType.Skill, CardRarity.Uncommon, TargetType.Self, true)
    {
        this.SecondaryCosts().Set(SilkResource.Id, BaseSilkCost);
    }

    public override CardAssetProfile AssetProfile => HornetCardAssets.ProfileFor(AssetEntry);

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        HornetHoverTips.Combine(
            base.AdditionalHoverTips,
            SilkResource.CreateHoverTip(base.IsMutable ? base.Owner : null));

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (base.Owner?.Creature == null)
        {
            return;
        }

        await PlayerCmd.GainEnergy(EnergyGain, base.Owner);
    }

    protected override void OnUpgrade()
    {
        // 升级后固定灵丝消耗 4 → 3，同步 RitsuLib 次级费用集合与卡面施放角标。
        this.SecondaryCosts().Set(SilkResource.Id, UpgradedSilkCost);
    }
}
