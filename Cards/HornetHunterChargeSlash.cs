using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Vfx.Utilities;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Audio;
using SilksongMod.Characters;
using SilksongMod.Mechanics;
using SilksongMod.Vfx;

using MegaCrit.Sts2.Core.HoverTips;
using SilksongMod.Powers;
namespace SilksongMod.Cards;

/// <summary>
/// 猎手纹章「蓄力斩」形态（初始牌 Basic，可自由删除/变形，不进入奖励/商店/随机/变形池）：
/// 3 费，攻击，保留，无【织针】标签；
/// 0.08s 冲至目标前方 → charge_hunter_slash（25 FPS）+ 能量环 + 正反交叉双弧大斩（间隔 0.15s）
/// → 对单个敌人造成 9(12) 点伤害 2 次并轻微震屏 → 平滑归位，随后独立产丝 +2 点；
/// 通过猎手纹章 <see cref="Relics.HornetHunterCrest.ChargeAttackCardType"/> 接入猎手【专注】乘区与跨纹章切换继承。
/// </summary>
public sealed class HornetHunterChargeSlash : HornetCrestChargeSlashCard
{
    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        HornetHoverTips.Combine(
            base.AdditionalHoverTips,
            HoverTipFactory.FromPower<HornetHunterFocusPower>());

    private const string AssetEntry = "silksong_mod_card_hornet_hunter_charge_slash";
    private const string SilkVar = "Silk";
    private const string RepeatVarName = "Repeat";

    internal const string ChargeAnimName = "charge_hunter_slash";
    internal const float ChargeBodyFps = 25f;
    internal const float BurstVfxFps = 20f;
    private const float LungeDuration = 0.08f;
    private const float SecondSlashDelayNormal = 0.15f;
    private const float HitDelayNormal = 0.06f;
    private const float PostHitWaitNormal = 0.16f;
    private const float BurstForwardOffset = 78f;
    private const float BurstVerticalOffset = -8f;
    private const float BurstScale = 1.15f;
    private const float FirstSlashVfxScale = 1.55f;
    private const float FirstSlashRotationDeg = -12f;
    private const float SecondSlashVfxScale = 1.60f;
    private const float SecondSlashRotationDeg = 15f;

    public HornetHunterChargeSlash()
        : base(AssetEntry)
    {
    }

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new DamageVar(9m, ValueProp.Move),
        new RepeatVar(2),
        new DynamicVar(SilkVar, 2m)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        int hits = Math.Max(1, base.DynamicVars[RepeatVarName].IntValue);
        await PerformHunterChargeSlashAsync(choiceContext, cardPlay, base.DynamicVars.Damage.BaseValue, hits);

        if (base.Owner == null)
        {
            return;
        }

        // 独立产丝 +2 点（不依赖【织针】词条，不触发织针产丝与疾风步；猎手专注仍可正常叠层）。
        await SilkResource.GainSilk(base.Owner, (int)base.DynamicVars[SilkVar].BaseValue, this);
    }

    private async Task PerformHunterChargeSlashAsync(
        PlayerChoiceContext choiceContext,
        CardPlay cardPlay,
        decimal damage,
        int hitCount)
    {
        Creature? ownerCreature = base.Owner?.Creature;
        HornetCreatureVisuals? visuals = HornetCreatureVisuals.TryGetForCreature(ownerCreature);
        Vector2? playerCenter = HornetCombatVfx.GetCreatureCenter(ownerCreature);
        Vector2? targetCenter = HornetCombatVfx.GetCreatureCenter(cardPlay.Target);

        try
        {
            // 阶段 1：0.08s 极快前冲到位。
            HornetCrestAttackCard.TryLungeToTarget(visuals, playerCenter, targetCenter, LungeDuration);
            await WaitForAsync(LungeDuration);

            // 阶段 2：到位瞬间本体挥砍（25 FPS）+ 第 1 斩音效 + 角色身前能量环 + 敌人第 1 道大弧斩。
            PlayChargeBody(ownerCreature, ChargeAnimName, ChargeBodyFps, SilksongAssetPaths.ChargeHunter1Sfx);

            Vector2? lungePos = HornetCrestAttackCard.ComputeLungePosition(playerCenter, targetCenter);
            if (lungePos.HasValue)
            {
                float dirX = targetCenter.HasValue && playerCenter.HasValue && targetCenter.Value.X < playerCenter.Value.X
                    ? -1f
                    : 1f;
                HornetCombatVfx.PlayChargeHunterBurst(
                    lungePos.Value + new Vector2(dirX * BurstForwardOffset, BurstVerticalOffset),
                    scale: BurstScale);
            }

            if (targetCenter.HasValue)
            {
                HornetCombatVfx.PlayCrestSlashOnTarget(
                    targetCenter.Value,
                    "crest_hunter_slash_vfx",
                    scale: FirstSlashVfxScale,
                    rotationDeg: FirstSlashRotationDeg);
            }

            // 阶段 3：间隔 0.15s 播放第 2 斩音效与反向大弧斩。
            await WaitForAsync(SecondSlashDelayNormal);
            HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.ChargeHunter2Sfx);
            if (targetCenter.HasValue)
            {
                HornetCombatVfx.PlayCrestSlashOnTarget(
                    targetCenter.Value,
                    "crest_hunter_slash_vfx",
                    scale: SecondSlashVfxScale,
                    rotationDeg: SecondSlashRotationDeg);
            }

            // 阶段 4：双斩命中瞬间结算伤害并轻微震屏，等特效完整展示后归位。
            await WaitForAsync(HitDelayNormal);
            await HornetCrestAttackCard.DealCrestAttackDamageAsync(
                this,
                choiceContext,
                cardPlay,
                damage,
                hitCount,
                slashVfxName: "crest_hunter_slash_vfx");
            NGame.Instance?.ScreenRumble(ShakeStrength.VeryWeak, ShakeDuration.Short, RumbleStyle.Rumble);
            await WaitForAsync(PostHitWaitNormal);
        }
        finally
        {
            await HornetCrestAttackCard.RestoreVisualsAfterAttackAsync(visuals);
        }
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars.Damage.UpgradeValueBy(3m);
    }
}
