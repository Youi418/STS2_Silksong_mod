using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Mechanics;
using STS2RitsuLib.Combat.SecondaryResources;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Cards;

/// <summary>
/// 新「大黄蜂（Hornet）」Batch 1 过渡验证牌「丝线编织」（暂时复用原占位牌位，Batch 2 正式替换为 `[猎手]缚丝`）：
/// 0 费 + 6 灵丝（通过 RitsuLib SecondaryCosts 挂载卡面耗丝角标与资源校验）；
/// 获得 8(12) 点格挡并回复 5(7) 点生命；每战回血次数受房间配额限制
/// （普通/事件战 1 次、精英战 2 次、首领战 4 次），超出配额后原回血量转化为等量额外格挡。
/// </summary>
public sealed class HornetSilkWeave : ModCardTemplate
{
    private const string AssetEntry = "silksong_mod_card_hornet_silk_weave";

    public HornetSilkWeave()
        : base(0, CardType.Skill, CardRarity.Basic, TargetType.Self, true)
    {
        // 附加卡牌第二费用（灵丝 6 点）：由 RitsuLib 统一接入 CanPlay / SpendResources / 卡面角标 / 联机历史
        this.SecondaryCosts().Set(SilkResource.Id, HornetBindRules.StandardBindSilkCost);
    }

    public override CardAssetProfile AssetProfile => HornetCardAssets.ProfileFor(AssetEntry);

    public override bool GainsBlock => true;

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        SilkResource.CreateHoverTip(base.Owner)
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new BlockVar(HornetBindRules.StandardBindBaseBlock, ValueProp.Move),
        new HealVar(HornetBindRules.StandardBindBaseHeal)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        // 6 点灵丝已在 RitsuLib SpendResources 阶段自动校验并扣除，这里只结算格挡、回血与超额转化。
        await HornetBindRules.ExecuteStandardBindAsync(
            choiceContext,
            base.Owner,
            base.DynamicVars.Block.BaseValue,
            base.DynamicVars.Heal.BaseValue,
            this,
            cardPlay,
            countsTowardHealQuota: true);
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars.Block.UpgradeValueBy(HornetBindRules.StandardBindUpgradeBlock);
        base.DynamicVars.Heal.UpgradeValueBy(HornetBindRules.StandardBindUpgradeHeal);
    }
}
