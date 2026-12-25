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
/// 漫游者纹章专属 `[漫游者]攻击`：1 费，攻击，带【织针】，造成 3(5) 点伤害 2 次（按牌产 1 丝）。
/// 专属演出：0.08s 前冲到位后，以 25 FPS 极速连播 2 次本体挥砍：
/// 第 1 刺在敌人处爆发 -14px / -8° 的速刺光并播 crest_wanderer_slash_1.ogg，等待 0.15s；
/// 第 2 刺在敌人处爆发 +14px / +10° 的交叉速刺光并播 crest_wanderer_slash_2.ogg，
/// 0.08s 后结算 2 段伤害，留 0.14s 展示刀光后平滑归位。
/// </summary>
public sealed class HornetWandererAttack : HornetCrestAttackCard
{
    private const string SlashVfxNameConst = "crest_wanderer_slash_vfx";
    private const float FirstStrikeWaitFast = 0.12f;
    private const float FirstStrikeWaitNormal = 0.15f;
    private const float HitDelayFast = 0.06f;
    private const float HitDelayNormal = 0.08f;
    private const float PostHitWaitFast = 0.11f;
    private const float PostHitWaitNormal = 0.14f;

    public HornetWandererAttack()
        : base("silksong_mod_card_hornet_wanderer_attack")
    {
    }

    protected override string SlashAnimName => "crest_wanderer_slash";

    protected override string? SlashVfxName => SlashVfxNameConst;

    protected override float SlashBodyFps => 25f;

    protected override float SlashVfxFps => 13f;

    protected override float SlashVfxScale => 1.25f;

    protected override string SlashSfxPath => SilksongAssetPaths.CrestWandererSlash1Sfx;

    protected override decimal BaseDamage => 3m;

    protected override decimal UpgradeDamage => 2m;

    protected override int HitCount => 2;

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

        try
        {
            // 0.08s 极快前冲到位。
            TryLungeToTarget(visuals, playerCenter, targetCenter, duration: 0.08f);
            await Cmd.CustomScaledWait(0.06f, 0.07f);

            // 第 1 刺：25 FPS 本体挥砍 + 交叉速刺光（偏上、略逆时针）+ 第 1 音效。
            TryPlayCrestBody(this, ownerCreature, SilksongAssetPaths.CrestWandererSlash1Sfx);
            if (targetCenter.HasValue)
            {
                HornetCombatVfx.PlayCrestSlashOnTarget(
                    targetCenter.Value,
                    SlashVfxNameConst,
                    scale: 1.25f,
                    offset: new Vector2(0f, -14f),
                    rotationDeg: -8f);
            }

            await Cmd.CustomScaledWait(FirstStrikeWaitFast, FirstStrikeWaitNormal);

            // 第 2 刺：重播 25 FPS 本体挥砍 + 交叉速刺光（偏下、略顺时针）+ 第 2 音效。
            TryPlayCrestBody(this, ownerCreature, SilksongAssetPaths.CrestWandererSlash2Sfx);
            if (targetCenter.HasValue)
            {
                HornetCombatVfx.PlayCrestSlashOnTarget(
                    targetCenter.Value,
                    SlashVfxNameConst,
                    scale: 1.25f,
                    offset: new Vector2(0f, 14f),
                    rotationDeg: 10f);
            }

            // 第 2 刺峰值瞬间结算 2 段伤害，再留完整展示时间后归位。
            await Cmd.CustomScaledWait(HitDelayFast, HitDelayNormal);
            await DealCrestAttackDamageAsync(
                this,
                choiceContext,
                cardPlay,
                damage,
                hitCount,
                slashVfxName: SlashVfxNameConst);
            await Cmd.CustomScaledWait(PostHitWaitFast, PostHitWaitNormal);
        }
        finally
        {
            await RestoreVisualsAfterAttackAsync(visuals);
        }
    }
}
