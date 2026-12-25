using System;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using SilksongMod.Assets;
using SilksongMod.Characters;
using SilksongMod.Mechanics;
using SilksongMod.Vfx;

namespace SilksongMod.Cards;

/// <summary>
/// 萨满纹章专属 `[萨满]攻击`：1 费，攻击，带【织针】，造成 5(8) 点伤害；
/// 除【织针】基础 1 丝外，额外再获得 1 点灵丝（总计回复 2 点，不吃萨满法术 +40% 加成）。
/// 专属演出：不前冲，原地播放 6 帧 crest_shaman_slash（18 FPS）+ crest_shaman_slash.ogg；
/// 约 0.09s 挥出瞬间从身前发射 8 帧墨蓝月牙剑气 crest_shaman_wave（30 FPS，FlipH=true 朝右，1.35×），
/// 飞行 0.26s 穿透敌人到达后结算伤害。
/// </summary>
public sealed class HornetShamanAttack : HornetCrestAttackCard
{
    private const int ExtraSilkOnPlay = 1;
    private const float WaveLaunchDelayFast = 0.07f;
    private const float WaveLaunchDelayNormal = 0.09f;
    private const float WaveTravelFast = 0.20f;
    private const float WaveTravelNormal = 0.26f;
    private const float WaveScale = 1.35f;
    private const float WaveForwardOffset = 36f;

    public HornetShamanAttack()
        : base("silksong_mod_card_hornet_shaman_attack")
    {
    }

    protected override string SlashAnimName => "crest_shaman_slash";

    protected override string? SlashVfxName => null;

    protected override float SlashBodyFps => 18f;

    protected override float SlashVfxFps => 30f;

    protected override float SlashVfxScale => WaveScale;

    protected override string SlashSfxPath => SilksongAssetPaths.CrestShamanSlashSfx;

    protected override bool ShouldLungeToTarget => false;

    protected override decimal BaseDamage => 5m;

    protected override decimal UpgradeDamage => 3m;

    protected override int HitCount => 1;

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await base.OnPlay(choiceContext, cardPlay);

        if (base.Owner != null)
        {
            await SilkResource.GainSilk(base.Owner, ExtraSilkOnPlay, this);
        }
    }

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
            // 原地挥剑（不前冲）：6 帧 @18 FPS + crest_shaman_slash.ogg。
            TryPlayCrestBody(this, ownerCreature);

            // 约 0.09s 挥出瞬间从大黄蜂前方发射 1.35× 墨蓝月牙剑气。
            await Cmd.CustomScaledWait(WaveLaunchDelayFast, WaveLaunchDelayNormal);

            if (playerCenter.HasValue && targetCenter.HasValue)
            {
                Vector2 delta = targetCenter.Value - playerCenter.Value;
                Vector2 forward = delta.LengthSquared() > 0.001f ? delta.Normalized() : Vector2.Right;
                Vector2 waveOrigin = playerCenter.Value + forward * WaveForwardOffset;
                HornetCombatVfx.PlayShamanSlashWave(
                    waveOrigin,
                    targetCenter.Value,
                    scale: WaveScale,
                    travelDuration: WaveTravelNormal);
            }

            // 剑气飞行 0.26s 到达敌人瞬间结算伤害。
            await Cmd.CustomScaledWait(WaveTravelFast, WaveTravelNormal);

            await DealCrestAttackDamageAsync(
                this,
                choiceContext,
                cardPlay,
                damage,
                hitCount,
                slashVfxName: null);
        }
        finally
        {
            await RestoreVisualsAfterAttackAsync(visuals);
        }
    }
}
