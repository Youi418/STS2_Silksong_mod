using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Audio;
using SilksongMod.Characters;
using SilksongMod.Mechanics;
using SilksongMod.Vfx;

namespace SilksongMod.Cards;

/// <summary>
/// 萨满纹章「蓄力斩」形态（罕见；非池代表形态，不进常规奖励/商店/随机生成/变形池，仅由切纹章替换或展示对齐生成，池权重严格 1×）：
/// 3 费，攻击，保留降费 1 次，无【织针】；<b>不前冲</b>，原地 charge_shaman_slash（25 FPS）+ 挥出 9 帧超大墨蓝圆盘水平剑气波
/// 疾飞 0.26s 贯穿目标，命中瞬间爆响并结算 14(20) 点伤害，独立产丝 +2。
/// </summary>
public sealed class HornetShamanChargeSlash : HornetCrestChargeSlashCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_shaman_charge_slash";
    private const string SilkVar = "Silk";

    internal const string ChargeAnimName = "charge_shaman_slash";
    internal const float ChargeBodyFps = 25f;
    internal const float DiscVfxFps = 30f;
    private const float LaunchDelayNormal = 0.14f;
    private const float DefaultTravelDuration = 0.26f;
    private const float ForwardOffset = 36f;

    public HornetShamanChargeSlash()
        : base(AssetEntry)
    {
    }

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new DamageVar(14m, ValueProp.Move),
        new DynamicVar(SilkVar, 2m)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await PerformShamanChargeSlashAsync(choiceContext, cardPlay, base.DynamicVars.Damage.BaseValue);

        if (base.Owner == null)
        {
            return;
        }

        await SilkResource.GainSilk(base.Owner, (int)base.DynamicVars[SilkVar].BaseValue, this);
    }

    private async Task PerformShamanChargeSlashAsync(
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
            // 不前冲：原地挥剑（25 FPS）+ 专属音效。
            PlayChargeBody(ownerCreature, ChargeAnimName, ChargeBodyFps, SilksongAssetPaths.ChargeShamanSfx);

            // 等 0.14s 挥剑瞬间发射超大墨蓝圆盘水平剑气波。
            await WaitForAsync(LaunchDelayNormal);

            float travelDuration = DefaultTravelDuration;
            if (playerCenter.HasValue && targetCenter.HasValue)
            {
                Vector2 delta = targetCenter.Value - playerCenter.Value;
                Vector2 forward = delta.LengthSquared() > 0.001f ? delta.Normalized() : Vector2.Right;
                Vector2 discOrigin = playerCenter.Value + forward * ForwardOffset;
                float launched = HornetCombatVfx.PlayShamanChargeDisc(discOrigin, targetCenter.Value);
                if (launched > 0f)
                {
                    travelDuration = launched;
                }
            }

            // 剑气波 0.26s 疾飞贯穿敌人：命中瞬间播爆响并结算伤害。
            await Cmd.CustomScaledWait(travelDuration * FastWaitRatio, travelDuration);
            HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.ChargeShamanImpactSfx);
            await HornetCrestAttackCard.DealCrestAttackDamageAsync(
                this,
                choiceContext,
                cardPlay,
                damage,
                slashVfxName: "charge_shaman_disc_vfx");
        }
        finally
        {
            await HornetCrestAttackCard.RestoreVisualsAfterAttackAsync(visuals);
        }
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars.Damage.UpgradeValueBy(6m);
    }
}
