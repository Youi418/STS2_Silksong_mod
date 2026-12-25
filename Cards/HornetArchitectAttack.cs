using System;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using SilksongMod.Assets;
using SilksongMod.Characters;
using SilksongMod.Vfx;

namespace SilksongMod.Cards;

/// <summary>
/// 建筑师纹章专属 `[建筑师]攻击`：1 费，攻击，带【织针】，造成 2(3) 点伤害 3 次（按牌产 1 丝）。
/// 专属演出：0.08s 前冲到位后，每 0.13s 连播 1 次本体挥砍（20 FPS）与敌人处螺旋钻光（1.30×，
/// 三道按 -16 / 0 / +16px 纵向错位），依次播放 crest_architect_stab_1/2/3.ogg；
/// 第 3 刺后 0.08s 结算 3 段伤害，再展示 0.14s 后平滑归位。
/// </summary>
public sealed class HornetArchitectAttack : HornetCrestAttackCard
{
    private const string SlashVfxNameConst = "crest_architect_slash_vfx";
    private const float TripleStabIntervalFast = 0.10f;
    private const float TripleStabIntervalNormal = 0.13f;
    private const float HitDelayFast = 0.06f;
    private const float HitDelayNormal = 0.08f;
    private const float PostHitWaitFast = 0.11f;
    private const float PostHitWaitNormal = 0.14f;

    public HornetArchitectAttack()
        : base("silksong_mod_card_hornet_architect_attack")
    {
    }

    protected override string SlashAnimName => "crest_architect_slash";

    protected override string? SlashVfxName => SlashVfxNameConst;

    protected override float SlashBodyFps => 20f;

    protected override float SlashVfxFps => 13f;

    protected override float SlashVfxScale => 1.30f;

    protected override string SlashSfxPath => SilksongAssetPaths.CrestArchitectStab1Sfx;

    protected override decimal BaseDamage => 2m;

    protected override decimal UpgradeDamage => 1m;

    protected override int HitCount => 3;

    protected override async Task PerformCrestAttackAsync(
        PlayerChoiceContext choiceContext,
        CardPlay cardPlay,
        decimal damage,
        int hitCount)
    {
        ArgumentNullException.ThrowIfNull(cardPlay.Target, "cardPlay.Target");

        Creature? ownerCreature = base.Owner?.Creature;
        HornetCreatureVisuals? visuals = HornetCreatureVisuals.TryGetForCreature(ownerCreature);
        Vector2? playerCenter = HornetCombatVfx.GetCreatureCenter(ownerCreature);
        Vector2? targetCenter = HornetCombatVfx.GetCreatureCenter(cardPlay.Target);
        int hits = Math.Max(1, hitCount);

        try
        {
            // 0.08s 极快前冲到位。
            TryLungeToTarget(visuals, playerCenter, targetCenter, duration: 0.08f);
            await Cmd.CustomScaledWait(0.06f, 0.07f);

            for (int hit = 0; hit < hits; hit++)
            {
                string sfx = hit switch
                {
                    0 => SilksongAssetPaths.CrestArchitectStab1Sfx,
                    1 => SilksongAssetPaths.CrestArchitectStab2Sfx,
                    _ => SilksongAssetPaths.CrestArchitectStab3Sfx,
                };
                TryPlayCrestBody(this, ownerCreature, sfx);

                if (targetCenter.HasValue)
                {
                    HornetCombatVfx.PlayCrestSlashOnTarget(
                        targetCenter.Value,
                        SlashVfxNameConst,
                        scale: 1.30f,
                        offset: new Vector2(0f, (hit - 1) * 16f));
                }

                if (hit < hits - 1)
                {
                    await Cmd.CustomScaledWait(TripleStabIntervalFast, TripleStabIntervalNormal);
                }
            }

            await Cmd.CustomScaledWait(HitDelayFast, HitDelayNormal);
            await DealCrestAttackDamageAsync(
                this,
                choiceContext,
                cardPlay,
                damage,
                hits,
                slashVfxName: SlashVfxNameConst);
            await Cmd.CustomScaledWait(PostHitWaitFast, PostHitWaitNormal);
        }
        finally
        {
            await RestoreVisualsAfterAttackAsync(visuals);
        }
    }
}
