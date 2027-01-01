using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Commands.Builders;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Audio;
using SilksongMod.Characters;
using SilksongMod.Mechanics;
using SilksongMod.Vfx;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 大黄蜂【弹反】状态（<see cref="PowerType.Buff"/>、<see cref="PowerStackType.Counter"/>，层数 = 可弹反的敌方攻击行动次数）：
/// - 通过 <see cref="ApplyParryAsync"/> 每次打入 1 层并将本层对应的基础反击伤害（6/10 等）入队；
/// - 敌方攻击行动（含多段攻击）期间：首次计算攻击者对持有者的攻击伤害时，由 <see cref="ModifyDamageMultiplicative"/>
///   绑定 <see cref="Data.ActiveParriedDealer"/> 并归零；仅该攻击者的后续段数继续归零，其他敌人的攻击不消耗本层；
/// - 整次攻击行动结束后（<see cref="AfterAttack"/>）：清空登记、取出队首基础反击伤害、消耗 1 层，
///   计算统一灵丝技能增伤倍率（萨满 / 伏特丝加法合并，四舍五入），播放原版三段十字连斩演出，
///   对存活攻击者造成加成后的【强制真实伤害】，并在伏特丝生效时追加 1 次雷击伤害；
/// - 敌方回合结束时清理待反击队列并移除剩余未触发的层数。
/// </summary>
public sealed class HornetParryPower : ModPowerTemplate
{
    private const string ClashAnimName = "cross_stitch_clash";
    private const string SkidAnimName = "cross_stitch_skid";
    private const float ClashBodyFps = 20f;
    private const float ClashFlashFps = 28f;
    private const float ClashFlashScale = 1.35f;
    private const float SlashImpactFps = 28f;
    private const float SlashImpactScale = 0.85f;
    private const float SkidFps = 18f;
    private const decimal FallbackCounterDamage = 6m;

    private sealed class Data
    {
        /// <summary>按层 FIFO 记录每层对应的基础反击伤害。</summary>
        public readonly Queue<decimal> CounterDamages = new();

        /// <summary>当前正在被本层弹反全程归零的攻击者。</summary>
        public Creature? ActiveParriedDealer;
    }

    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetParryPowerIcon(),
            SilksongAssetPaths.VanillaHornetParryPowerIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetParryPowerIcon(),
            SilksongAssetPaths.VanillaHornetParryPowerIconPlaceholder));

    public override LocString Description
    {
        get
        {
            bool high = SilksongModSettings.HighCeilingMode;
            if (!base.IsMutable || base.Owner == null)
            {
                return new LocString("powers", base.Id.Entry + (high ? ".preview" : ".preview_standard"));
            }

            LocString description = new("powers", base.Id.Entry + (high ? ".description" : ".description_standard"));
            description.Add("Amount", Amount);
            return description;
        }
    }

    protected override object InitInternalData()
    {
        return new Data();
    }

    /// <summary>施加 1 层【弹反】并将本层对应的基础反击伤害入队。</summary>
    public static async Task ApplyParryAsync(
        PlayerChoiceContext choiceContext,
        Creature target,
        decimal baseCounterDamage,
        CardModel? cardSource)
    {
        if (target == null || target.IsDead || baseCounterDamage <= 0m)
        {
            return;
        }

        HornetParryPower? power = await PowerCmd.Apply<HornetParryPower>(
            choiceContext,
            target,
            1m,
            target,
            cardSource);
        if (power == null)
        {
            return;
        }

        power.GetInternalData<Data>().CounterDamages.Enqueue(baseCounterDamage);
        power.Flash();
    }

    /// <summary>
    /// 敌方多段攻击的每一段均归零（只要仍持有层数或正在被同一攻击者弹反全程），
    /// 超出后续 ModifyHpLost 阶段，任何一段都不造成伤害。
    /// </summary>
    public override decimal ModifyDamageMultiplicative(
        Creature? target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        CardPlay? cardPlay)
    {
        if (base.Owner == null
            || target != base.Owner
            || dealer == null
            || dealer.Side != CombatSide.Enemy
            || !props.IsPoweredAttack())
        {
            return 1m;
        }

        if (Amount <= 0)
        {
            return 1m;
        }

        Data data = GetInternalData<Data>();
        if (data.ActiveParriedDealer == null)
        {
            // 仅在真实攻击行动中绑定（IsAttacking 在 AttackCommand.Execute 期间为 true），
            // 避免意图预览等非结算路径误绑定。
            if (!dealer.IsAttacking)
            {
                return 1m;
            }

            data.ActiveParriedDealer = dealer;
            return 0m;
        }

        // 本层已被另一名敌人占用：不归零该敌人的攻击，避免 1 层弹反抵消全场。
        return ReferenceEquals(data.ActiveParriedDealer, dealer) ? 0m : 1m;
    }

    /// <summary>兜底登记本次攻击者（仅当尚未绑定时）；严禁在此提前消耗层数或反击。</summary>
    public override Task AfterDamageReceived(
        PlayerChoiceContext choiceContext,
        Creature target,
        DamageResult result,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource)
    {
        if (base.Owner == null
            || target != base.Owner
            || dealer == null
            || dealer.Side != CombatSide.Enemy
            || !props.IsPoweredAttack()
            || Amount <= 0
            || !dealer.IsAttacking)
        {
            return Task.CompletedTask;
        }

        Data data = GetInternalData<Data>();
        if (data.ActiveParriedDealer == null)
        {
            data.ActiveParriedDealer = dealer;
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// 整次敌方攻击行动（含全部段数）结束后统一消 1 层、反击并播放原版三段十字连斩演出。
    /// </summary>
    public override async Task AfterAttack(PlayerChoiceContext choiceContext, AttackCommand command)
    {
        if (base.Owner == null || command?.Attacker == null)
        {
            return;
        }

        Data data = GetInternalData<Data>();
        Creature? dealer = data.ActiveParriedDealer;
        if (!ReferenceEquals(command.Attacker, dealer))
        {
            return;
        }

        data.ActiveParriedDealer = null;

        Creature owner = base.Owner;
        decimal baseCounterDamage = data.CounterDamages.Count > 0
            ? data.CounterDamages.Dequeue()
            : FallbackCounterDamage;

        if (Amount > 0)
        {
            await PowerCmd.Decrement(this);
        }

        if (dealer == null || owner.IsDead)
        {
            return;
        }

        decimal multiplier = HornetVoltFilamentPower.GetSilkSkillDamageMultiplier(owner.Player);
        decimal counterDamage = Math.Round(baseCounterDamage * multiplier, MidpointRounding.AwayFromZero);
        await PlayParryCounterPerformanceAsync(choiceContext, owner, dealer, counterDamage);
    }

    private static async Task PlayParryCounterPerformanceAsync(
        PlayerChoiceContext choiceContext,
        Creature owner,
        Creature dealer,
        decimal counterDamage)
    {
        HornetCreatureVisuals? visuals = HornetCreatureVisuals.TryGetForCreature(owner);
        Vector2? ownerCenter = HornetCombatVfx.GetCreatureCenter(owner);
        Vector2? dealerCenter = !dealer.IsDead ? HornetCombatVfx.GetCreatureCenter(dealer) : null;
        bool voltActive = HornetVoltFilamentPower.IsActiveFor(owner);

        // ===== 段 1：拼刀瞬间（Parry Clash + hornet_parry.wav + Parry Clash Effect） =====
        HornetCreatureVisuals.TryPlayForCreature(
            owner,
            ClashAnimName,
            vfxName: null,
            sfxPath: SilksongAssetPaths.CrossStitchParrySfx,
            fps: ClashBodyFps);

        if (ownerCenter.HasValue && HornetCombatVfx.HasFrames(ClashFrame))
        {
            HornetCombatVfx.PlayAtPosition(
                ownerCenter.Value + new Vector2(28f, -24f),
                ClashFrame,
                fps: ClashFlashFps,
                scale: ClashFlashScale,
                rotationRadians: 0f,
                loops: 1);
        }

        await Cmd.CustomScaledWait(0.18f, 0.22f);

        // ===== 段 2：十字连斩爆发（原版 Parry Cross Slash：隐藏本体 + 3 轨连斩 + Slash Impact 1） =====
        try
        {
            if (visuals != null && GodotObject.IsInstanceValid(visuals))
            {
                visuals.SetVisualBodyVisible(false);
            }

            HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.CrossStitchSlashSfx);

            // 在攻击者中心（若已阵亡则回退主角身前）播放原版 3 轨 Hornet_cross_slash_extra 连斩。
            Vector2? slashOrigin = dealerCenter ?? (ownerCenter.HasValue ? ownerCenter.Value + new Vector2(120f, 0f) : null);
            if (slashOrigin.HasValue)
            {
                HornetCombatVfx.PlayCrossSlashStyle(
                    slashOrigin.Value,
                    CrossSlashFrame,
                    scale: 0.85f,
                    durationScale: 1.0f);

                if (HornetCombatVfx.HasFrames(SlashImpact1Frame))
                {
                    HornetCombatVfx.PlayAtPosition(
                        slashOrigin.Value,
                        SlashImpact1Frame,
                        fps: SlashImpactFps,
                        scale: SlashImpactScale,
                        rotationRadians: Mathf.DegToRad(-24f),
                        loops: 1);
                    HornetCombatVfx.PlayAtPosition(
                        slashOrigin.Value,
                        SlashImpact1Frame,
                        fps: SlashImpactFps,
                        scale: SlashImpactScale,
                        rotationRadians: Mathf.DegToRad(24f),
                        loops: 1);
                }

                if (voltActive && HornetCombatVfx.HasFrames(ZapFrame))
                {
                    // 伏特丝：十字绣反击时以 Additive 叠播紫电弧（cross_stitch_zap，6 帧 @20 FPS）。
                    HornetCombatVfx.PlayAtPosition(
                        slashOrigin.Value,
                        ZapFrame,
                        fps: 20f,
                        scale: 0.9f,
                        rotationRadians: 0.357f,
                        loops: 1,
                        additive: true);
                }
            }

            if (voltActive)
            {
                HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.ToolVoltOverlaySfx);
            }

            await Cmd.CustomScaledWait(0.26f, 0.32f);

            if (counterDamage > 0m && !dealer.IsDead && !owner.IsDead)
            {
                if (SilksongModSettings.HighCeilingMode)
                {
                    await HornetTrueDamageRules.DealForcedTrueDamageAsync(
                        choiceContext,
                        dealer,
                        counterDamage,
                        owner,
                        null);
                }
                else
                {
                    await CreatureCmd.Damage(
                        choiceContext,
                        dealer,
                        counterDamage,
                        ValueProp.Unpowered,
                        owner,
                        null,
                        null);
                }
            }

            if (voltActive && !dealer.IsDead && !owner.IsDead)
            {
                await HornetVoltFilamentPower.ApplyBonusDamageAsync(
                    choiceContext,
                    owner,
                    new List<Creature> { dealer },
                    1,
                    playSfx: false);
            }

            // 让 3 轨十字连斩尾帧完整展示后再现身收招。
            if (CombatManager.Instance.IsInProgress && !CombatManager.Instance.IsOverOrEnding)
            {
                await Cmd.CustomScaledWait(0.22f, 0.28f);
            }
        }
        finally
        {
            // ===== 段 3：必复显守卫 + Parry Recovery Skid 滑步收招 =====
            if (visuals != null && GodotObject.IsInstanceValid(visuals))
            {
                visuals.SetVisualBodyVisible(true);
            }

            bool combatStillRunning = CombatManager.Instance.IsInProgress && !CombatManager.Instance.IsOverOrEnding;
            if (combatStillRunning && !owner.IsDead)
            {
                HornetCreatureVisuals.TryPlayForCreature(
                    owner,
                    SkidAnimName,
                    vfxName: null,
                    fps: SkidFps);
                await Cmd.CustomScaledWait(0.18f, 0.24f);
            }
        }
    }

    /// <summary>敌方回合结束：清理待反击队列并移除剩余未触发的弹反层数。</summary>
    public override async Task AfterSideTurnEnd(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (side != CombatSide.Enemy || base.Owner == null)
        {
            return;
        }

        Data data = GetInternalData<Data>();
        data.CounterDamages.Clear();
        data.ActiveParriedDealer = null;

        if (Amount > 0)
        {
            await PowerCmd.Remove(this);
        }
    }

    private static string ClashFrame(int index) =>
        SilksongAssetPaths.SpellVfxFrame("cross_stitch/clash", "clash", index);

    private static string CrossSlashFrame(int index) =>
        SilksongAssetPaths.SpellVfxFrame("cross_stitch/cross_slash", "cross_slash", index);

    private static string SlashImpact1Frame(int index) =>
        SilksongAssetPaths.SpellVfxFrame("cross_stitch/slash_impact1", "slash_impact1", index);

    private static string ZapFrame(int index) =>
        index < 6 ? SilksongAssetPaths.ZapVfxFrame("cross_stitch_zap", index) : string.Empty;
}
