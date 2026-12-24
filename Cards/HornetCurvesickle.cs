using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Audio;
using SilksongMod.Characters;
using SilksongMod.Vfx;

namespace SilksongMod.Cards;

/// <summary>
/// 红色工具「曲镰」：罕见，1 费 / 弹药 2(3)，攻击 / 单体；
/// 造成 8(12) 点伤害 2 次；打出结算后若仍有弹药，自动返回手牌（每回合限回手 2 次，与弧爪共享基类回手逻辑）。
/// 原版表现：ToolThrow Q / Alt Q（8 帧 @40 FPS 交替）→ 0.05s 出手播 throw_effect + tool_curvesickle.ogg →
/// 同弧爪完全一致的 ToolBoomerang.json 0.80s / -2000°/s 上扬回旋曲线：
/// curve_claw_upg_fly（20 FPS，1.30×）→ 0.40s 与 0.62s 各播 curve_claw_upg_stick（20 FPS）并结算第 1 / 2 段。
/// </summary>
public sealed class HornetCurvesickle : HornetRedToolCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_curvesickle";
    private const int HitCount = 2;

    public HornetCurvesickle()
        : base(1, CardType.Attack, CardRarity.Uncommon, TargetType.AnyEnemy, AssetEntry)
    {
    }

    protected override int BaseAmmo => 2;

    protected override bool ReturnsToHandWhileAmmoRemains => true;

    protected override IEnumerable<DynamicVar> RedToolVars =>
    [
        new DamageVar(8m, ValueProp.Move),
        new RepeatVar(HitCount)
    ];

    protected override async Task OnPlayRedToolAsync(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (base.Owner == null)
        {
            return;
        }

        Creature? target = cardPlay.Target;
        if (target == null)
        {
            return;
        }

        HornetCreatureVisuals.TryPlayForCreature(
            base.Owner.Creature,
            NextRegularToolThrowAnimName(),
            vfxName: null,
            sfxPath: null,
            fps: ToolThrowFps);

        Vector2? originOpt = GetToolCastOrigin(base.Owner.Creature);
        Vector2? targetOpt = HornetCombatVfx.GetCreatureCenter(target);

        decimal damage = base.DynamicVars.Damage.BaseValue;
        await WaitToolTimingAsync(0.05f);
        if (originOpt.HasValue)
        {
            HornetCombatVfx.PlayToolThrowEffect(originOpt.Value, scale: 0.9f);
        }

        HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.ToolCurvesickleSfx);
        if (originOpt.HasValue && targetOpt.HasValue)
        {
            HornetCombatVfx.PlayToolCurveClawBoomerang(
                originOpt.Value,
                targetOpt.Value,
                upgraded: true,
                curveDuration: 0.80f,
                scale: 1.30f);
        }

        await WaitToolTimingAsync(0.40f);
        if (!target.IsDead)
        {
            await ExecuteRedToolHitAsync(this, choiceContext, cardPlay, target, damage);
        }

        await WaitToolTimingAsync(0.22f);
        if (!target.IsDead)
        {
            await ExecuteRedToolHitAsync(this, choiceContext, cardPlay, target, damage);
        }

        await WaitToolTimingAsync(0.18f);
    }

    protected override void OnUpgradeRedTool()
    {
        base.DynamicVars.Damage.UpgradeValueBy(4m);
    }
}
