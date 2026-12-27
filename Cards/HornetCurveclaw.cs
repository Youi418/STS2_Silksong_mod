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
/// 红色工具「弧爪」：普通，1 费 / 弹药 2(3)，攻击 / 单体；
/// 对单个敌人造成 6(8) 点伤害 2 次；本次出牌最后一轮结束时若仍有弹药，直接置入抽牌堆顶（不进弃牌堆；
/// 配【速射索】重放时等整张牌全部轮次重放完毕再置顶，弹药耗尽则正常进弃牌堆）。
/// 原版表现：ToolThrow Q / Alt Q（8 帧 @40 FPS 交替）→ 0.05s 出手播 throw_effect + tool_curveclaw.ogg →
/// 严格还原 ToolBoomerang.json：总时长 0.80s、flySpinSpeed=-2000°/s，curve_claw_fly（20 FPS，1.25×）按
/// x 0→1(0.40s)→-0.2(0.80s)、y 持续上扬的高抛弧线回旋；0.40s 与 0.62s 各播 curve_claw_stick（20 FPS）
/// 并分别结算第 1 / 第 2 段（完整 await 不漏段）。
/// </summary>
public sealed class HornetCurveclaw : HornetRedToolCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_curveclaw";
    private const int HitCount = 2;

    public HornetCurveclaw()
        : base(1, CardType.Attack, CardRarity.Common, TargetType.AnyEnemy, AssetEntry)
    {
    }

    protected override int BaseAmmo => 2;

    /// <summary>仍有弹药时在最后一轮出牌收尾直接置入抽牌堆顶（不进弃牌堆）。</summary>
    protected override bool PutOnTopOfDrawPileWhileAmmoRemains => true;

    protected override IEnumerable<DynamicVar> RedToolVars =>
    [
        new DamageVar(6m, ValueProp.Move),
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

        HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.ToolCurveclawSfx);
        if (originOpt.HasValue && targetOpt.HasValue)
        {
            HornetCombatVfx.PlayToolCurveClawBoomerang(
                originOpt.Value,
                targetOpt.Value,
                upgraded: false,
                curveDuration: 0.80f,
                scale: 1.25f);
        }

        // 0.40s 首次命中结算第 1 段 → 0.62s 回程掠过结算第 2 段 → 等 0.80s 回旋曲线完整结束。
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
        base.DynamicVars.Damage.UpgradeValueBy(2m);
    }
}
