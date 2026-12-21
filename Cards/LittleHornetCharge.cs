using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using SilksongMod.Mechanics;
using SilksongMod.Powers;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Cards;

/// <summary>
/// 初始牌「蓄力」：
/// 2 费技能，【佩戴】（无【滞空】），空中可打出（打出后由 AirbornePower.AfterCardPlayed
/// 按原牌 LittleHornetCharge 无【滞空】正常触发落地，不会因变形出的「蓄力攻击」带【滞空】而卡在空中）。
/// 打出后进入蓄力状态（挂载可见的 <see cref="ChargingPower"/>）：
/// 禁用「攻击」「下劈」以及蓄力期间由「冲刺」替换出的「冲刺攻击」，
/// 并将自身原地替换为「蓄力攻击」（共占 1 个【佩戴】逻辑槽位）。
/// </summary>
public sealed class LittleHornetCharge : LittleHornetInitialCardTemplate
{
    private const string AssetEntry = "silksong_mod_card_little_hornet_charge";

    public LittleHornetCharge()
        : base(2, CardType.Skill, CardRarity.Basic, TargetType.Self, true)
    {
    }

    public override CardAssetProfile AssetProfile => HornetCardAssets.ProfileFor(AssetEntry);

    protected override IEnumerable<CardKeyword> InitialKeywords => [];

    /// <summary>蓄力期间禁用「蓄力」；空中可打出（无【滞空】，打出后立即落地）。</summary>
    protected override bool IsPlayableInCurrentState()
    {
        return base.Owner == null || !LittleHornetRules.IsCharging(base.Owner);
    }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (base.Owner == null || base.CombatState == null)
        {
            return;
        }

        if (base.Owner.Creature.GetPower<ChargingPower>() == null)
        {
            await PowerCmd.Apply<ChargingPower>(choiceContext, base.Owner.Creature, 1m, base.Owner.Creature, this);
        }

        // 打出后原地（同逻辑槽位）替换为当前激活纹章的「蓄力攻击」：由 OnPlayWrapper 在结算后执行 Transform 并强制回手。
        base.TransformIntoAfterPlay = LittleHornetCrestRules.CreateActiveCrestCard(
            base.CombatState,
            base.Owner,
            LittleHornetCrestCardKind.ChargeAttack);
    }
}
