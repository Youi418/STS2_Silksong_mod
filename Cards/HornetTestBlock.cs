using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.ValueProps;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Cards;

/// <summary>
/// [测试] 格挡验证：0 费技能，尝试获得 10 点格挡。
/// 用于实机验证「完全无格挡」全局硬拦截：正常情况下结算后格挡仍为 0，不弹格挡特效。
/// 阶段二验收入口，后续可直接从初始卡组/注册表中移除。
/// </summary>
public sealed class HornetTestBlock : ModCardTemplate
{
    private const string AssetEntry = "silksong_mod_card_hornet_test_block";

    public HornetTestBlock()
        : base(0, CardType.Skill, CardRarity.Token, TargetType.Self, false)
    {
    }

    public override CardAssetProfile AssetProfile => HornetCardAssets.ProfileFor(AssetEntry);

    public override bool GainsBlock => true;

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new BlockVar(10m, ValueProp.Move)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await CreatureCmd.GainBlock(base.Owner.Creature, base.DynamicVars.Block, cardPlay);
    }
}
