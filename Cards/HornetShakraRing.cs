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
/// 红色工具「投掷环」：罕见，1 费 / 弹药 3(4)，攻击 / 全体；
/// 对随机存活敌人弹射 4(5) 次，每次基础造成 5 点伤害；单次出牌内按目标独立累计命中次数，
/// 后续命中该目标的伤害每次递减 -1（单怪 5 段依次 5/4/3/2/1，保底最低 1 点）。
/// 目标选择严格使用确定性 RNG <c>RunState.Rng.CombatTargets.NextItem</c>，每次命中前实时过滤死亡敌人。
/// 原版表现：ToolThrow Q / Alt Q（8 帧 @40 FPS 交替）→ 0.05s 出手播 throw_effect + tool_shakra_ring.ogg →
/// 按 ToolRing.json speed=50 + ptRingTrail：金色飞环（1.25×）带亮金色 Line2D 拖尾飞向第 1 目标 0.20s，
/// 随后每次折射弹跳 0.14s；每次抵达同步播受击火花并结算该段递减伤害。
/// </summary>
public sealed class HornetShakraRing : HornetRedToolCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_shakra_ring";
    private const string HitsVarName = "Hits";
    private const string BonusVarName = "Bonus";
    private const int BaseHits = 4;
    private const decimal BaseDamage = 5m;
    private const decimal HitPenalty = 1m;
    private const float FirstFlightDuration = 0.20f;
    private const float BounceInterval = 0.14f;

    private readonly record struct RingHit(Creature Target, decimal Damage);

    public HornetShakraRing()
        : base(1, CardType.Attack, CardRarity.Uncommon, TargetType.AllEnemies, AssetEntry)
    {
    }

    protected override int BaseAmmo => 3;

    protected override IEnumerable<DynamicVar> RedToolVars =>
    [
        new DamageVar(BaseDamage, ValueProp.Move),
        new DynamicVar(HitsVarName, BaseHits),
        new DynamicVar(BonusVarName, HitPenalty)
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

        int hits = base.DynamicVars[HitsVarName].IntValue;
        decimal baseDamage = base.DynamicVars.Damage.BaseValue;
        decimal penalty = base.DynamicVars[BonusVarName].BaseValue;

        // 确定性随机（联机同步安全）：仅使用游戏内置 RunState.Rng.CombatTargets。
        var rng = owner.RunState.Rng.CombatTargets;
        List<RingHit> plan = [];
        Dictionary<Creature, int> hitCounts = [];
        for (int i = 0; i < hits; i++)
        {
            List<Creature> alive = SnapshotAliveEnemies(combatState);
            if (alive.Count == 0)
            {
                break;
            }

            Creature? target = rng.NextItem(alive);
            if (target == null || target.IsDead)
            {
                continue;
            }

            hitCounts.TryGetValue(target, out int previousHits);
            decimal hitDamage = System.Math.Max(1m, baseDamage - penalty * previousHits);
            plan.Add(new RingHit(target, hitDamage));
            hitCounts[target] = previousHits + 1;
        }

        if (plan.Count == 0)
        {
            return;
        }

        // 0.05s 离手帧踢出投掷环与投掷音效。
        await WaitToolTimingAsync(0.05f);
        Vector2? originOpt = GetToolCastOrigin(owner.Creature);
        if (originOpt.HasValue)
        {
            HornetCombatVfx.PlayToolThrowEffect(originOpt.Value, scale: 0.9f);
        }

        HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.ToolShakraRingSfx);

        // 投掷环沿随机目标位置连续折线弹射（纯表现层；每次抵达同步播火花闪光）。
        if (originOpt.HasValue)
        {
            List<Vector2> bouncePositions = [];
            Vector2 fallback = originOpt.Value;
            foreach (RingHit hit in plan)
            {
                Vector2? center = HornetCombatVfx.GetCreatureCenter(hit.Target);
                Vector2 position = center ?? fallback;
                bouncePositions.Add(position);
                fallback = position;
            }

            HornetCombatVfx.PlayToolShakraRingRicochet(
                originOpt.Value,
                bouncePositions,
                firstFlightDuration: FirstFlightDuration,
                bounceInterval: BounceInterval,
                scale: 1.25f);
        }

        // 逐段按飞行时间 await 同步结算递减伤害（每次飞抵目标即弹出该段伤害数字）。
        for (int index = 0; index < plan.Count; index++)
        {
            await WaitToolTimingAsync(index == 0 ? FirstFlightDuration : BounceInterval);

            List<Creature> alive = SnapshotAliveEnemies(combatState);
            if (alive.Count == 0)
            {
                break;
            }

            RingHit hit = plan[index];
            Creature target = hit.Target;
            decimal damage = hit.Damage;
            if (target == null || target.IsDead)
            {
                Creature? retarget = rng.NextItem(alive);
                if (retarget == null || retarget.IsDead)
                {
                    continue;
                }

                target = retarget;
                hitCounts.TryGetValue(target, out int previousHits);
                damage = System.Math.Max(1m, baseDamage - penalty * previousHits);
                hitCounts[target] = previousHits + 1;
            }

            await ExecuteRedToolHitAsync(this, choiceContext, cardPlay, target, damage);
        }
    }

    protected override void OnUpgradeRedTool()
    {
        base.DynamicVars[HitsVarName].UpgradeValueBy(1m);
    }
}
