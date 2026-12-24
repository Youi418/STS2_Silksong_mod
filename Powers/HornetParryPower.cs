using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Audio;
using SilksongMod.Characters;
using SilksongMod.Vfx;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Powers;

/// <summary>
/// 大黄蜂【弹反】状态（<see cref="PowerType.Buff"/>、<see cref="PowerStackType.Counter"/>，层数 = 反击伤害）：
/// - 敌人下次攻击（受力量加成的攻击伤害）命中持有者时伤害减半（即使被格挡完全挡住也算命中）；
/// - 命中触发源码级三段演出：
///   1) 拼刀瞬间：Parry Clash 本体动作 + hornet_parry.wav + Parry Clash Effect 闪光；
///   2) 十字连斩：try...finally 临时隐藏本体视觉，播放 hornet_cross_stitch_ability_v2.wav
///      + 原版 Hornet_cross_slash_extra 3 轨叠合十字连斩 + 攻击者中心 Slash Impact R Big（Slash Impact 1）；
///   3) 滑步收招：finally 复显本体并播 Parry Recovery Skid。
/// - 随后立即移除本 Power，对存活攻击者反击 <see cref="PowerModel.Amount"/> 点伤害（<see cref="ValueProp.Unpowered"/>）；
/// - 敌方回合结束时若未触发则自动消失；单回合内多次打出「十字绣」叠加层数后按叠加后的总额结算。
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

    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetParryPowerIcon(),
            SilksongAssetPaths.VanillaHornetParryPowerIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.HornetParryPowerIcon(),
            SilksongAssetPaths.VanillaHornetParryPowerIconPlaceholder));

    /// <summary>敌人下次攻击伤害减半。</summary>
    public override decimal ModifyDamageMultiplicative(
        Creature? target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        CardPlay? cardPlay)
    {
        if (target != base.Owner
            || dealer == null
            || dealer.Side != CombatSide.Enemy
            || !props.IsPoweredAttack())
        {
            return 1m;
        }

        return 0.5m;
    }

    /// <summary>
    /// 敌人攻击命中持有者后（含被格挡完全挡住）：拼刀 → 十字连斩 → 结算反击 → 滑步收招。
    /// </summary>
    public override async Task AfterDamageReceived(
        PlayerChoiceContext choiceContext,
        Creature target,
        DamageResult result,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource)
    {
        if (target != base.Owner
            || dealer == null
            || dealer.Side != CombatSide.Enemy
            || !props.IsPoweredAttack())
        {
            return;
        }

        decimal counterDamage = Amount;
        bool voltActive = HornetVoltFilamentPower.IsActiveFor(base.Owner);
        await PowerCmd.Remove(this);

        HornetCreatureVisuals? visuals = HornetCreatureVisuals.TryGetForCreature(base.Owner);
        Vector2? ownerCenter = HornetCombatVfx.GetCreatureCenter(base.Owner);
        Vector2? dealerCenter = !dealer.IsDead ? HornetCombatVfx.GetCreatureCenter(dealer) : null;

        // ===== 段 1：拼刀瞬间（Parry Clash + hornet_parry.wav + Parry Clash Effect） =====
        HornetCreatureVisuals.TryPlayForCreature(
            base.Owner,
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

            if (counterDamage > 0m && !dealer.IsDead && !base.Owner.IsDead)
            {
                await CreatureCmd.Damage(choiceContext, dealer, counterDamage, ValueProp.Unpowered, base.Owner, null, null);
            }

            if (voltActive && !dealer.IsDead && !base.Owner.IsDead)
            {
                await HornetVoltFilamentPower.ApplyBonusDamageAsync(
                    choiceContext,
                    base.Owner,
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
            if (combatStillRunning && !base.Owner.IsDead)
            {
                HornetCreatureVisuals.TryPlayForCreature(
                    base.Owner,
                    SkidAnimName,
                    vfxName: null,
                    fps: SkidFps);
                await Cmd.CustomScaledWait(0.18f, 0.24f);
            }
        }
    }

    /// <summary>敌方回合结束：若未触发弹反则自动移除本 Power。</summary>
    public override async Task AfterSideTurnEnd(
        PlayerChoiceContext choiceContext,
        CombatSide side,
        IEnumerable<Creature> participants)
    {
        if (side == CombatSide.Enemy && base.Owner.GetPower<HornetParryPower>() != null)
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
