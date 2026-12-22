using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Characters;
using SilksongMod.Mechanics;
using STS2RitsuLib.Combat.SecondaryResources;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Cards;

/// <summary>
/// 大黄蜂（Hornet）纹章专属 `[纹章]缚丝` 抽象基类：
/// - 0 费 + 6 灵丝（RitsuLib SecondaryCosts，自动接入卡面耗丝角标/可打出判定/实际扣丝）；
/// - 技能，不实现 <see cref="IHornetSlotCard"/>，天然不可插入白槽；
/// - 结算标准缚丝底座：获得 8(12) 点格挡 + 回复 5(7) 点生命（每战普通/事件 1、精英 2、首领 4 次配额，超额转化等量格挡）；
/// - 保留当前专注，并激活本回合“下张攻击牌触发双倍专注倍率”，抽 1 张牌；
/// - 出牌时播放战斗动作 "hunter_bind" + 特效 "hunter_bind_vfx" + 音效 hunter_bind.ogg。
/// </summary>
public abstract class HornetCrestBindCard : ModCardTemplate
{
    public const string BindAnimName = "hunter_bind";
    public const string BindVfxName = "hunter_bind_vfx";

    private readonly string _assetEntry;

    protected HornetCrestBindCard(string assetEntry)
        : base(0, CardType.Skill, CardRarity.Basic, TargetType.Self, true)
    {
        _assetEntry = assetEntry;
        // 附加卡牌第二费用（灵丝 6 点）：由 RitsuLib 统一接入 CanPlay / SpendResources / 卡面角标 / 联机历史
        this.SecondaryCosts().Set(SilkResource.Id, HornetBindRules.StandardBindSilkCost);
    }

    public override CardAssetProfile AssetProfile => HornetCardAssets.ProfileFor(_assetEntry);

    public override bool GainsBlock => true;

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        SilkResource.CreateHoverTip(base.Owner)
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new BlockVar(HornetBindRules.StandardBindBaseBlock, ValueProp.Move),
        new HealVar(HornetBindRules.StandardBindBaseHeal),
        new CardsVar(1)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (base.Owner == null)
        {
            return;
        }

        HornetCreatureVisuals.TryPlayForCreature(
            base.Owner.Creature,
            BindAnimName,
            BindVfxName,
            SilksongAssetPaths.HunterBindSfx);

        // 6 点灵丝已在 RitsuLib SpendResources 阶段自动校验并扣除，这里只结算格挡、回血（含超额转格挡）、专注与抽牌。
        await HornetBindRules.ExecuteStandardBindAsync(
            choiceContext,
            base.Owner,
            base.DynamicVars.Block.BaseValue,
            base.DynamicVars.Heal.BaseValue,
            this,
            cardPlay,
            countsTowardHealQuota: true);

        // 保留当前专注：不修改 FocusHits；激活本回合“下张攻击牌触发双倍专注倍率”。
        HornetHunterFocusRules.ActivateDoubleFocus(base.Owner);

        await CardPileCmd.Draw(choiceContext, base.DynamicVars.Cards.BaseValue, base.Owner);
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars.Block.UpgradeValueBy(HornetBindRules.StandardBindUpgradeBlock);
        base.DynamicVars.Heal.UpgradeValueBy(HornetBindRules.StandardBindUpgradeHeal);
    }
}
