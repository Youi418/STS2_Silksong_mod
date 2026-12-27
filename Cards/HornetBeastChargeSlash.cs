using Godot;
using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Characters;
using SilksongMod.Mechanics;
using SilksongMod.Powers;
using SilksongMod.Vfx;

using MegaCrit.Sts2.Core.HoverTips;
namespace SilksongMod.Cards;

/// <summary>
/// 野兽纹章「蓄力斩」形态（罕见；非池代表形态，不进常规奖励/商店/随机生成/变形池，仅由切纹章替换或展示对齐生成，池权重严格 1×）：
/// 3 费，攻击，保留降费 1 次，无【织针】；0.09s 猛扑至目标前方 → charge_beast_slash（15 FPS）+ 巨爪狂撕
/// （持有【野兽缚丝】<see cref="HornetBeastBindPower"/> 时自动切换为猩红狂暴巨爪 charge_beast_rage_vfx）
/// → 对单个敌人造成 15(22) 点伤害，对自身施加 1 层原版【缓冲】（<see cref="BufferPower"/>）并独立产丝 +1。
/// </summary>
public sealed class HornetBeastChargeSlash : HornetCrestChargeSlashCard
{
    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        HornetHoverTips.Combine(
            base.AdditionalHoverTips,
            HoverTipFactory.FromPower<BufferPower>(),
            HoverTipFactory.Static(StaticHoverTip.Block),
            HornetHoverTips.Bind());

    private const string AssetEntry = "silksong_mod_card_hornet_beast_charge_slash";
    private const string SilkVar = "Silk";

    internal const string ChargeAnimName = "charge_beast_slash";
    internal const float ChargeBodyFps = 15f;
    internal const float VfxFrameDuration = 0.042f;
    private const float LungeDuration = 0.09f;
    private const float HitDelayNormal = 0.07f;
    private const float PostHitWaitNormal = 0.20f;
    private const float VfxScale = 1.45f;

    public HornetBeastChargeSlash()
        : base(AssetEntry)
    {
    }

    /// <summary>是否处于本回合【野兽缚丝】狂暴状态（命中时自动切换猩红巨爪）。</summary>
    private bool IsBeastBindActive =>
        base.IsMutable && base.Owner?.Creature?.GetPower<HornetBeastBindPower>() != null;

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new DamageVar(15m, ValueProp.Move),
        new DynamicVar(SilkVar, 1m)
    ];

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await PerformBeastChargeSlashAsync(choiceContext, cardPlay, base.DynamicVars.Damage.BaseValue);

        if (base.Owner == null)
        {
            return;
        }

        await PowerCmd.Apply<BufferPower>(
            choiceContext,
            base.Owner.Creature,
            1m,
            base.Owner.Creature,
            this);

        await SilkResource.GainSilk(base.Owner, (int)base.DynamicVars[SilkVar].BaseValue, this);
    }

    private async Task PerformBeastChargeSlashAsync(
        PlayerChoiceContext choiceContext,
        CardPlay cardPlay,
        decimal damage)
    {
        Creature? ownerCreature = base.Owner?.Creature;
        HornetCreatureVisuals? visuals = HornetCreatureVisuals.TryGetForCreature(ownerCreature);
        Vector2? playerCenter = HornetCombatVfx.GetCreatureCenter(ownerCreature);
        Vector2? targetCenter = HornetCombatVfx.GetCreatureCenter(cardPlay.Target);
        string vfxName = IsBeastBindActive ? "charge_beast_rage_vfx" : "charge_beast_vfx";

        try
        {
            // 0.09s 猛扑至目标前方。
            HornetCrestAttackCard.TryLungeToTarget(visuals, playerCenter, targetCenter, LungeDuration);
            await WaitForAsync(LungeDuration);

            // 到位瞬间本体挥砍（15 FPS）+ 专属音效 + 敌人身上巨爪狂撕（12 帧，约 0.50s）。
            PlayChargeBody(ownerCreature, ChargeAnimName, ChargeBodyFps, SilksongAssetPaths.ChargeBeastSfx);
            if (targetCenter.HasValue)
            {
                HornetCombatVfx.PlayCrestSlashOnTarget(
                    targetCenter.Value,
                    vfxName,
                    scale: VfxScale,
                    frameDuration: VfxFrameDuration);
            }

            await WaitForAsync(HitDelayNormal);
            await HornetCrestAttackCard.DealCrestAttackDamageAsync(
                this,
                choiceContext,
                cardPlay,
                damage,
                slashVfxName: vfxName);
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
