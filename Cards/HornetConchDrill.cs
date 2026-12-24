using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Combat;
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
/// 红色工具「螺切刃」：罕见，1 费 / 弹药 1(2)，攻击 / 单体；
/// 对主目标造成 2(3) 点伤害 6 次；每次命中时，若场上存在其他存活敌人，以确定性 RNG
/// （<c>RunState.Rng.CombatTargets.NextFloat / NextItem</c>）按递减概率弹射至随机其他存活敌人造成等量伤害：
/// 起始 75%，每成功弹射 1 次降低 15%（75%→60%→45%→30%→15%→0%）。
/// 主目标中途死亡则停止剩余主段数；弹射目标死亡不影响其余段数。
/// 原版表现：ToolThrowAlt Q（8 帧 @40 FPS = 0.20s）→ 0.05s 出手播 throw_effect + tool_conch_drill.ogg →
/// conch_shot（18 FPS，朝右不翻，1.30×）高速直钻主目标 0.24s → 在主目标处钻击并向每个弹射目标射出
/// 锐角弹射螺钻（每发 0.18s）；等 0.29s（0.05s + 0.24s）抵达主目标后按 0.04s 错峰结算主命中与弹射命中。
/// </summary>
public sealed class HornetConchDrill : HornetRedToolCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_conch_drill";
    private const int HitCount = 6;
    private const decimal BaseDamage = 2m;
    private const double InitialRicochetChance = 0.75;
    private const double RicochetChanceDecay = 0.15;
    private const float DrillFlightDuration = 0.24f;
    private const float DrillSpinDuration = 0.18f;
    private const float RicochetFlightDuration = 0.18f;
    private const float HitInterval = 0.04f;

    private readonly record struct ConchHit(Creature? RicochetTarget);

    public HornetConchDrill()
        : base(1, CardType.Attack, CardRarity.Uncommon, TargetType.AnyEnemy, AssetEntry)
    {
    }

    protected override int BaseAmmo => 1;

    protected override IEnumerable<DynamicVar> RedToolVars =>
    [
        new DamageVar(BaseDamage, ValueProp.Move),
        new RepeatVar(HitCount)
    ];

    protected override async Task OnPlayRedToolAsync(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        var owner = base.Owner;
        ICombatState? combatState = base.CombatState;
        Creature? primary = cardPlay.Target;
        if (owner == null || combatState == null || primary == null)
        {
            return;
        }

        HornetCreatureVisuals.TryPlayForCreature(
            owner.Creature,
            ToolThrowAltAnimName,
            vfxName: null,
            sfxPath: null,
            fps: ToolThrowAltFps);

        decimal damage = base.DynamicVars.Damage.BaseValue;
        int repeats = base.DynamicVars.Repeat.IntValue;

        // 确定性随机预结算弹射计划（供同一套轨迹播放 VFX 与逐段伤害结算）。
        var rng = owner.RunState.Rng.CombatTargets;
        List<ConchHit> plan = [];
        double chance = InitialRicochetChance;
        for (int i = 0; i < repeats; i++)
        {
            Creature? ricochetTarget = null;
            List<Creature> others = [];
            foreach (Creature enemy in SnapshotAliveEnemies(combatState))
            {
                if (!ReferenceEquals(enemy, primary))
                {
                    others.Add(enemy);
                }
            }

            if (others.Count > 0 && chance > 0.0001)
            {
                if (rng.NextFloat() < chance)
                {
                    Creature? picked = rng.NextItem(others);
                    if (picked != null && !picked.IsDead)
                    {
                        ricochetTarget = picked;
                        chance -= RicochetChanceDecay;
                    }
                }
            }

            plan.Add(new ConchHit(ricochetTarget));
        }

        // 0.05s 离手帧释放螺切刃与钻击音效。
        await WaitToolTimingAsync(0.05f);
        Vector2? originOpt = GetToolCastOrigin(owner.Creature);
        if (originOpt.HasValue)
        {
            HornetCombatVfx.PlayToolThrowEffect(originOpt.Value, scale: 0.9f);
        }

        HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.ToolConchDrillSfx);

        Vector2? primaryCenterOpt = HornetCombatVfx.GetCreatureCenter(primary);
        if (originOpt.HasValue && primaryCenterOpt.HasValue)
        {
            List<Vector2> ricochetCenters = [];
            foreach (ConchHit hit in plan)
            {
                if (hit.RicochetTarget == null)
                {
                    continue;
                }

                Vector2? center = HornetCombatVfx.GetCreatureCenter(hit.RicochetTarget);
                if (center.HasValue)
                {
                    ricochetCenters.Add(center.Value);
                }
            }

            HornetCombatVfx.PlayToolConchDrill(
                originOpt.Value,
                primaryCenterOpt.Value,
                ricochetCenters,
                mainFlightDuration: DrillFlightDuration,
                spinDuration: DrillSpinDuration,
                ricochetFlightDuration: RicochetFlightDuration,
                scale: 1.30f);
        }

        // 等 0.24s 飞行抵达主目标（总计 0.29s）后，按 0.04s 错峰结算主命中与弹射命中。
        await WaitToolTimingAsync(DrillFlightDuration);

        bool firstHit = true;
        foreach (ConchHit hit in plan)
        {
            if (primary.IsDead)
            {
                break;
            }

            if (!firstHit)
            {
                await WaitToolTimingAsync(HitInterval);
            }

            firstHit = false;
            await ExecuteRedToolHitAsync(this, choiceContext, cardPlay, primary, damage);

            Creature? ricochet = hit.RicochetTarget;
            if (ricochet != null && !ricochet.IsDead)
            {
                await WaitToolTimingAsync(HitInterval);
                await ExecuteRedToolHitAsync(this, choiceContext, cardPlay, ricochet, damage);
            }
        }
    }

    protected override void OnUpgradeRedTool()
    {
        base.DynamicVars.Damage.UpgradeValueBy(1m);
    }
}
