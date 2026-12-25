using System;
using Godot;
using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Characters;
using SilksongMod.Mechanics;
using SilksongMod.Vfx;

namespace SilksongMod.Cards;

/// <summary>
/// 建筑师纹章「蓄力斩」形态（罕见；非池代表形态，不进常规奖励/商店/随机生成/变形池，仅由切纹章替换或展示对齐生成，池权重严格 1×）：
/// 3 费，攻击，保留降费 1 次，无【织针】；0.08s 冲至目标前方 → charge_architect_slash（18 FPS）
/// + 敌人身上间隔 0.18s 连续爆发 2 次大型螺旋超级钻头 → 对单个敌人造成 4(5) 点伤害 5 次并独立产丝 +1。
/// </summary>
public sealed class HornetArchitectChargeSlash : HornetCrestChargeSlashCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_architect_charge_slash";
    private const string SilkVar = "Silk";
    private const string RepeatVarName = "Repeat";

    internal const string ChargeAnimName = "charge_architect_slash";
    internal const float ChargeBodyFps = 18f;
    internal const float VfxFrameDuration = 0.060f;
    private const float LungeDuration = 0.08f;
    private const float SecondBurstDelayNormal = 0.18f;
    private const float HitDelayNormal = 0.06f;
    private const float PostHitWaitNormal = 0.18f;
    private const float VfxScale = 1.50f;

    public HornetArchitectChargeSlash()
        : base(AssetEntry)
    {
    }

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new DamageVar(4m, ValueProp.Move),
        new RepeatVar(5),
        new DynamicVar(SilkVar, 1m)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        int hits = Math.Max(1, base.DynamicVars[RepeatVarName].IntValue);
        await PerformArchitectChargeSlashAsync(choiceContext, cardPlay, base.DynamicVars.Damage.BaseValue, hits);

        if (base.Owner == null)
        {
            return;
        }

        await SilkResource.GainSilk(base.Owner, (int)base.DynamicVars[SilkVar].BaseValue, this);
    }

    private async Task PerformArchitectChargeSlashAsync(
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
            // 0.08s 极快前冲到位。
            HornetCrestAttackCard.TryLungeToTarget(visuals, playerCenter, targetCenter, LungeDuration);
            await WaitForAsync(LungeDuration);

            // 到位瞬间本体挥砍（18 FPS）+ 专属音效 + 敌人身上第 1 次螺旋钻头爆发。
            PlayChargeBody(ownerCreature, ChargeAnimName, ChargeBodyFps, SilksongAssetPaths.ChargeArchitectSfx);
            if (targetCenter.HasValue)
            {
                HornetCombatVfx.PlayCrestSlashOnTarget(
                    targetCenter.Value,
                    "charge_architect_vfx",
                    scale: VfxScale,
                    frameDuration: VfxFrameDuration);
            }

            // 间隔 0.18s 连续爆发第 2 次螺旋钻头。
            await WaitForAsync(SecondBurstDelayNormal);
            if (targetCenter.HasValue)
            {
                HornetCombatVfx.PlayCrestSlashOnTarget(
                    targetCenter.Value,
                    "charge_architect_vfx",
                    scale: VfxScale,
                    frameDuration: VfxFrameDuration);
            }

            // 第 2 次爆发峰值结算 5 段伤害，等特效完整展示后归位。
            await WaitForAsync(HitDelayNormal);
            await HornetCrestAttackCard.DealCrestAttackDamageAsync(
                this,
                choiceContext,
                cardPlay,
                damage,
                hitCount,
                slashVfxName: "charge_architect_vfx");
            await WaitForAsync(PostHitWaitNormal);
        }
        finally
        {
            await HornetCrestAttackCard.RestoreVisualsAfterAttackAsync(visuals);
        }
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars.Damage.UpgradeValueBy(1m);
    }
}
