using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Audio;
using SilksongMod.Characters;
using SilksongMod.Vfx;

using MegaCrit.Sts2.Core.HoverTips;
using SilksongMod.Mechanics;
namespace SilksongMod.Cards;

/// <summary>
/// 红色工具「爆燃囊」：罕见，1 费 / 弹药 1(2)，攻击 / 全体；
/// 对全体敌人造成 12(16) 点伤害并施加 2 层【易伤】。
/// 原版表现：ToolThrow Q / Alt Q（8 帧 @40 FPS 交替）→ 0.05s 出手播 throw_effect →
/// 按 ThrowVelocity=(14,20) 高抛物线投出 bomb_lit（15 FPS，1.30×，飞行 0.38s）→
/// 抵达敌阵中心先播 bomb_explode_antic（2 帧 @15 FPS = 0.13s）→ 引爆瞬间播 tool_pimpilo_explode.ogg +
/// bomb_explode（3 帧 @20 FPS = 0.15s，1.75×）并原子结算全体伤害与易伤。
/// </summary>
public sealed class HornetPimpilo : HornetRedToolCard
{
    protected override IEnumerable<IHoverTip> ExtraRedToolHoverTips =>
        HornetHoverTips.Combine(
            HoverTipFactory.FromPower<VulnerablePower>());

    private const string AssetEntry = "silksong_mod_card_hornet_pimpilo";
    private const decimal BaseDamage = 12m;
    private const decimal VulnerableStacks = 2m;
    private const float BombTravelDuration = 0.38f;
    private const float BombAnticDuration = 2f / 15f;

    public HornetPimpilo()
        : base(1, CardType.Attack, CardRarity.Uncommon, TargetType.AllEnemies, AssetEntry)
    {
    }

    protected override int BaseAmmo => 1;

    protected override IEnumerable<DynamicVar> RedToolVars =>
    [
        new DamageVar(BaseDamage, ValueProp.Move),
        new PowerVar<VulnerablePower>(VulnerableStacks)
    ];

    protected override async Task OnPlayRedToolAsync(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        var owner = base.Owner;
        ICombatState? combatState = base.CombatState;
        if (owner == null || combatState == null)
        {
            return;
        }

        HornetCreatureVisuals.TryPlayForCreature(
            owner.Creature,
            NextRegularToolThrowAnimName(),
            vfxName: null,
            sfxPath: null,
            fps: ToolThrowFps);

        Vector2? originOpt = GetToolCastOrigin(owner.Creature);
        Vector2? enemyCenterOpt = HornetCombatVfx.GetEnemySideCenter(combatState);

        await WaitToolTimingAsync(0.05f);
        if (originOpt.HasValue)
        {
            HornetCombatVfx.PlayToolThrowEffect(originOpt.Value, scale: 0.9f);
        }

        if (originOpt.HasValue && enemyCenterOpt.HasValue)
        {
            HornetCombatVfx.PlayToolPimpiloBomb(originOpt.Value, enemyCenterOpt.Value, duration: BombTravelDuration, scale: 1.30f);
        }

        // 等 0.38s 抛物线 + 0.13s 引爆前摇（总计 0.56s）到引爆瞬间，才播爆炸音并结算。
        await WaitToolTimingAsync(BombTravelDuration + BombAnticDuration);

        HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.ToolPimpiloExplodeSfx);

        await DamageCmd.Attack(base.DynamicVars.Damage.BaseValue)
            .FromCard(this, cardPlay)
            .WithNoAttackerAnim()
            .TargetingAllOpponents(combatState)
            .Execute(choiceContext);

        decimal vulnerable = base.DynamicVars["VulnerablePower"].BaseValue;
        if (vulnerable <= 0m)
        {
            return;
        }

        foreach (Creature enemy in SnapshotAliveEnemies(combatState))
        {
            if (enemy.IsDead || !enemy.CanReceivePowers)
            {
                continue;
            }

            await PowerCmd.Apply<VulnerablePower>(
                choiceContext,
                enemy,
                vulnerable,
                owner.Creature,
                this);
        }
    }

    protected override void OnUpgradeRedTool()
    {
        base.DynamicVars.Damage.UpgradeValueBy(4m);
    }
}
