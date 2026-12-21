using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Cards;

/// <summary>
/// 初始牌「跳跃」（阶段二占位版）：
/// 1 费技能，当前阶段为空动作占位。
/// TODO（后续阶段）：
/// - 进入空中状态（必须通过跳跃、猎手冲刺攻击或其他特定效果进入，下劈不是进入手段）；
/// - 空中状态减伤、落地与【滞空】/【限空】规则接入。
/// </summary>
public sealed class HornetJump : ModCardTemplate
{
    private const string AssetEntry = "silksong_mod_card_hornet_jump";

    public HornetJump()
        : base(1, CardType.Skill, CardRarity.Basic, TargetType.Self, true)
    {
    }

    public override CardAssetProfile AssetProfile => HornetCardAssets.ProfileFor(AssetEntry);

    protected override Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        // 占位：暂不产生任何游戏效果（后续阶段替换为进入空中状态）。
        return Task.CompletedTask;
    }
}
