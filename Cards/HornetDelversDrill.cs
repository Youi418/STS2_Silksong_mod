using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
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
/// 红色工具「掘洞钻」：罕见，1 费 / 弹药 2（升级不加弹药），攻击 / 单体；
/// 钻击 4(6) 次，每次造成 3 点伤害（<see cref="ValueProp.Move"/>，由 WeaverSpindle 抵消力量并正常与格挡/易伤结算）；
/// 每次命中后剥离目标 1 层【正面增益】（仅 <see cref="PowerType.Buff"/>，过滤首领阶段 / 不可移除核心机制 Buff）：
/// 计数型（Counter）经 PowerCmd.ModifyAmount -1，单层型（Single）经 PowerCmd.Remove 移除。
/// 原版表现：Screw_Attack 本体动作（8 帧 @16 FPS）+ tool_delvers_drill.ogg 启动 → 前冲到目标上方钻击并播
/// tool_delvers_drill_loop.ogg → 每次命中在目标处播放 screw_impact（4 帧 @18 FPS）并同步结算该段 3 点伤害与
/// 正面 Buff 剥离（确定性选取首个可剥离 Buff）→ finally 必归位。
/// </summary>
public sealed class HornetDelversDrill : HornetRedToolCard
{
    protected override IEnumerable<IHoverTip> ExtraRedToolHoverTips =>
        HornetHoverTips.Combine(
            HoverTipFactory.Static(StaticHoverTip.Block));

    private const string AssetEntry = "silksong_mod_card_hornet_delvers_drill";
    private const string ScrewAttackAnimName = "screw_attack";
    private const decimal BaseDamage = 3m;
    private const int BaseRepeats = 4;
    private const int UpgradeRepeatsDelta = 2;
    private const float HitInterval = 0.07f;

    private static readonly string[] ProtectedPowerNameTokens =
    [
        "Minion",
        "Split",
        "Awaken",
        "Invinc",
        "Phase",
        "ModeShift",
        "Burrow",
        "Asleep",
        "Loyalty",
        "Adaptable",
        "Reattach",
        "DieForYou",
        "ShowOff",
        "SteamEruption",
        "Dominion",
        "Respawn",
        "Rebirth",
        "Boss",
    ];

    public HornetDelversDrill()
        : base(1, CardType.Attack, CardRarity.Uncommon, TargetType.AnyEnemy, AssetEntry)
    {
    }

    protected override int BaseAmmo => 2;

    protected override int UpgradeAmmoDelta => 0;

    protected override IEnumerable<DynamicVar> RedToolVars =>
    [
        new DamageVar(BaseDamage, ValueProp.Move),
        new RepeatVar(BaseRepeats)
    ];

    protected override async Task OnPlayRedToolAsync(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        var owner = base.Owner;
        if (owner == null)
        {
            return;
        }

        // 《丝之歌》原版 Screw_Attack 钻击本体动作（8 帧 @16 FPS）+ 启动音效。
        HornetCreatureVisuals.TryPlayForCreature(
            owner.Creature,
            ScrewAttackAnimName,
            vfxName: null,
            sfxPath: null,
            fps: HornetCreatureVisuals.ScrewAttackFps);

        HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.ToolDelversDrillSfx);

        decimal damage = base.DynamicVars.Damage.BaseValue;
        int repeats = base.DynamicVars.Repeat.IntValue;
        Creature? target = cardPlay.Target;
        HornetCreatureVisuals? visuals = HornetCreatureVisuals.TryGetForCreature(owner.Creature);

        try
        {
            // 前冲到目标上方 / 正面钻击。
            Vector2? targetCenterOpt = HornetCombatVfx.GetCreatureCenter(target);
            if (visuals != null
                && GodotObject.IsInstanceValid(visuals)
                && targetCenterOpt.HasValue)
            {
                visuals.TweenVisualToGlobalPosition(targetCenterOpt.Value + new Vector2(0f, -30f), 0.14f);
            }

            await WaitToolTimingAsync(0.14f);
            HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.ToolDelversDrillLoopSfx);

            if (target == null)
            {
                return;
            }

            for (int hit = 0; hit < repeats; hit++)
            {
                if (target.IsDead || owner.Creature.IsDead)
                {
                    break;
                }

                Vector2? targetCenter = HornetCombatVfx.GetCreatureCenter(target);
                if (targetCenter.HasValue)
                {
                    HornetCombatVfx.PlayToolDelversDrillImpact(targetCenter.Value, scale: 1.15f);
                }

                await ExecuteRedToolHitAsync(this, choiceContext, cardPlay, target, damage);

                if (!target.IsDead)
                {
                    await StripOneSafeBuffAsync(choiceContext, target, owner.Creature);
                }

                if (hit < repeats - 1)
                {
                    await WaitToolTimingAsync(HitInterval);
                }
            }
        }
        finally
        {
            if (visuals != null && GodotObject.IsInstanceValid(visuals))
            {
                visuals.RestoreVisualPosition(0.14f);
            }
        }
    }

    protected override void OnUpgradeRedTool()
    {
        base.DynamicVars.Repeat.UpgradeValueBy(UpgradeRepeatsDelta);
    }

    /// <summary>剥离目标 1 层可安全移除的正面 Buff（确定性取目标 Powers 列表中首个符合条件者）。</summary>
    private async Task StripOneSafeBuffAsync(PlayerChoiceContext choiceContext, Creature target, Creature applier)
    {
        if (target == null || target.IsDead || !target.CanReceivePowers)
        {
            return;
        }

        PowerModel? selected = null;
        foreach (PowerModel power in target.Powers)
        {
            if (IsSafeStrippableBuff(power))
            {
                selected = power;
                break;
            }
        }

        if (selected == null)
        {
            return;
        }

        if (selected.StackType == PowerStackType.Counter)
        {
            await PowerCmd.ModifyAmount(choiceContext, selected, -1m, applier, this);
        }
        else
        {
            await PowerCmd.Remove(selected);
        }
    }

    /// <summary>
    /// 安全过滤：仅剥离可见、正向、可被死亡移除且不触发致命判定的 Buff；
    /// 排除 <see cref="MinionPower"/> 及名称含阶段 / 分裂 / 重生 / 不可移除机制关键字的 Power。
    /// </summary>
    private static bool IsSafeStrippableBuff(PowerModel? power)
    {
        if (power == null || power.Owner == null || power.Owner.IsDead)
        {
            return false;
        }

        if (!power.IsVisible || power.Type != PowerType.Buff || power.Amount <= 0)
        {
            return false;
        }

        if (!power.ShouldPowerBeRemovedAfterOwnerDeath() || !power.ShouldOwnerDeathTriggerFatal())
        {
            return false;
        }

        if (power is MinionPower)
        {
            return false;
        }

        string typeName = power.GetType().Name;
        foreach (string token in ProtectedPowerNameTokens)
        {
            if (typeName.Contains(token, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        return true;
    }
}
