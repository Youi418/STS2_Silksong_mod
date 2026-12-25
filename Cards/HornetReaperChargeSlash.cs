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
/// 收割者纹章「蓄力斩」形态（罕见；非池代表形态，不进常规奖励/商店/随机生成/变形池，仅由切纹章替换或展示对齐生成，池权重严格 1×）：
/// 3 费，攻击，保留降费 1 次，无【织针】；0.09s 冲至目标前方 → charge_reaper_slash（15 FPS）+ 巨型亮白弯月大镰上挑斩
/// → 对单个敌人造成 15(22) 点伤害并独立产丝 +1；
/// 若本回合已打出【收割者】缚丝（持有 <see cref="Powers.HornetReaperBindPower"/>），命中时由该 Power 追加 1 张【灵丝球】。
/// </summary>
public sealed class HornetReaperChargeSlash : HornetCrestChargeSlashCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_reaper_charge_slash";
    private const string SilkVar = "Silk";

    internal const string ChargeAnimName = "charge_reaper_slash";
    internal const float ChargeBodyFps = 15f;
    internal const float VfxFrameDuration = 0.075f;
    private const float LungeDuration = 0.09f;
    private const float HitDelayNormal = 0.06f;
    private const float PostHitWaitNormal = 0.20f;
    private const float VfxScale = 1.55f;

    public HornetReaperChargeSlash()
        : base(AssetEntry)
    {
    }

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new DamageVar(15m, ValueProp.Move),
        new DynamicVar(SilkVar, 1m)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await PerformReaperChargeSlashAsync(choiceContext, cardPlay, base.DynamicVars.Damage.BaseValue);

        if (base.Owner == null)
        {
            return;
        }

        await SilkResource.GainSilk(base.Owner, (int)base.DynamicVars[SilkVar].BaseValue, this);
    }

    private async Task PerformReaperChargeSlashAsync(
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

            // 到位瞬间本体挥砍（15 FPS）+ 专属音效 + 敌人身上巨型亮白弯月大镰上挑斩。
            PlayChargeBody(ownerCreature, ChargeAnimName, ChargeBodyFps, SilksongAssetPaths.ChargeReaperSfx);
            if (targetCenter.HasValue)
            {
                HornetCombatVfx.PlayCrestSlashOnTarget(
                    targetCenter.Value,
                    "charge_reaper_vfx",
                    scale: VfxScale,
                    frameDuration: VfxFrameDuration);
            }

            await WaitForAsync(HitDelayNormal);
            await HornetCrestAttackCard.DealCrestAttackDamageAsync(
                this,
                choiceContext,
                cardPlay,
                damage,
                slashVfxName: "charge_reaper_vfx");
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
