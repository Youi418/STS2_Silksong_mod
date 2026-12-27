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

using MegaCrit.Sts2.Core.HoverTips;
namespace SilksongMod.Cards;

/// <summary>
/// 远航者纹章「蓄力斩」形态（罕见；非池代表形态，不进常规奖励/商店/随机生成/变形池，仅由切纹章替换或展示对齐生成，池权重严格 1×）：
/// 3 费，攻击，保留降费 1 次，无【织针】，带【强制真实伤害】关键词；
/// 0.09s 冲至目标前方 → charge_seafarer_slash（18 FPS）蓄势 → 约 0.12s 刺出瞬间敌人身上爆发超大海蓝破甲撕裂斩波
/// → 对单个敌人造成 18(25) 点强制真实伤害（经 <see cref="HornetTrueDamageRules"/> 结算：无视格挡/减伤/无形/锁血）并独立产丝 +1。
/// </summary>
public sealed class HornetSeafarerChargeSlash : HornetCrestChargeSlashCard
{
    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        HornetHoverTips.Combine(
            base.AdditionalHoverTips,
            HornetHoverTips.Bind());

    private const string AssetEntry = "silksong_mod_card_hornet_seafarer_charge_slash";
    private const string SilkVar = "Silk";

    internal const string ChargeAnimName = "charge_seafarer_slash";
    internal const float ChargeBodyFps = 18f;
    internal const float VfxFrameDuration = 0.075f;
    private const float LungeDuration = 0.09f;
    private const float ThrustDelayNormal = 0.12f;
    private const float HitDelayNormal = 0.05f;
    private const float PostHitWaitNormal = 0.20f;
    private const float VfxScale = 1.60f;

    public HornetSeafarerChargeSlash()
        : base(AssetEntry)
    {
    }

    public override IEnumerable<CardKeyword> CanonicalKeywords =>
    [
        CardKeyword.Retain,
        SilkKeywords.ForcedTrueDamageKeyword
    ];

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new DamageVar(18m, HornetTrueDamageRules.ForcedTrueDamageProps),
        new DynamicVar(SilkVar, 1m)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await PerformSeafarerChargeSlashAsync(choiceContext, cardPlay, base.DynamicVars.Damage.BaseValue);

        if (base.Owner == null)
        {
            return;
        }

        await SilkResource.GainSilk(base.Owner, (int)base.DynamicVars[SilkVar].BaseValue, this);
    }

    private async Task PerformSeafarerChargeSlashAsync(
        PlayerChoiceContext choiceContext,
        CardPlay cardPlay,
        decimal damage)
    {
        Creature? ownerCreature = base.Owner?.Creature;
        HornetCreatureVisuals? visuals = HornetCreatureVisuals.TryGetForCreature(ownerCreature);
        Vector2? playerCenter = HornetCombatVfx.GetCreatureCenter(ownerCreature);
        Vector2? targetCenter = HornetCombatVfx.GetCreatureCenter(cardPlay.Target);

        try
        {
            // 0.09s 极快前冲到位。
            HornetCrestAttackCard.TryLungeToTarget(visuals, playerCenter, targetCenter, LungeDuration);
            await WaitForAsync(LungeDuration);

            // 到位瞬间播放蓄势→刺出动作（18 FPS）+ 专属音效。
            PlayChargeBody(ownerCreature, ChargeAnimName, ChargeBodyFps, SilksongAssetPaths.ChargeSeafarerSfx);

            // 约 0.12s 蓄势完毕刺出瞬间，敌人身上爆发超大海蓝破甲撕裂斩波。
            await WaitForAsync(ThrustDelayNormal);
            if (targetCenter.HasValue)
            {
                HornetCombatVfx.PlayCrestSlashOnTarget(
                    targetCenter.Value,
                    "charge_seafarer_vfx",
                    scale: VfxScale,
                    frameDuration: VfxFrameDuration);
            }

            // 结算强制真实伤害，等特效完整展示后归位。
            await WaitForAsync(HitDelayNormal);
            await HornetCrestAttackCard.DealCrestAttackDamageAsync(
                this,
                choiceContext,
                cardPlay,
                damage,
                forcedTrueDamage: true,
                slashVfxName: "charge_seafarer_vfx");
            await WaitForAsync(PostHitWaitNormal);
        }
        finally
        {
            await HornetCrestAttackCard.RestoreVisualsAfterAttackAsync(visuals);
        }
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars.Damage.UpgradeValueBy(7m);
    }
}
