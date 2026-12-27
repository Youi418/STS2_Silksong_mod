using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Gold;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Assets;
using SilksongMod.Audio;
using SilksongMod.Characters;
using SilksongMod.Vfx;

namespace SilksongMod.Cards;

/// <summary>
/// 红色工具「念珠炮」：稀有，1 费 / 弹药 2（升级不加弹药），攻击 / 单体；
/// 每次出牌（含【速射索】重放轮次）消耗至多 40(60) 金币（按 5 的整数倍向下取整，<c>PlayerCmd.LoseGold(..., GoldLossType.Spent)</c>），
/// 每消耗 5 金币发射 1 发子弹造成 7(8) 点普通伤害（<see cref="ValueProp.Move"/>，走红工具力量抵消机制）；
/// 本轮金币不足 5 时发射 0 发且不扣金币。
/// 原版表现：Rosary_Cannon_Charge（6 帧 @18 FPS = 0.33s）→ Rosary_Cannon_Shoot（5 帧 @18 FPS）+ tool_rosary_cannon.ogg →
/// 按 0.07s 间隔连射红金念珠弹 rosary_shot（3 帧 @25 FPS，朝右，1.30×，0.18s 飞行，暖红金微拖尾）→
/// 每发命中播 rosary_break（2 帧 @15 FPS）碎裂火花并同步结算伤害。
/// </summary>
public sealed class HornetRosaryCannon : HornetRedToolCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_rosary_cannon";
    private const string RosaryCannonChargeAnimName = "rosary_cannon_charge";
    private const string RosaryCannonShootAnimName = "rosary_cannon_shoot";
    private const string GoldCapVarName = "GoldCap";
    private const decimal BaseDamage = 7m;
    private const int GoldPerShot = 5;
    private const int BaseGoldCap = 40;
    private const int UpgradeGoldCapDelta = 20;

    /// <summary>Rosary_Cannon_Charge 6 帧 @18 FPS = 0.333s。</summary>
    private const float ChargeDuration = 6f / 18f;

    /// <summary>Rosary_Cannon_Shoot 连射间隔 0.07s。</summary>
    private const float ShotInterval = 0.07f;

    /// <summary>单发红金念珠弹飞行时长 0.18s（缩放 1.30×，带暖红金微拖尾）。</summary>
    private const float ShotTravelDuration = 0.18f;

    private const float ShotScale = 1.30f;

    public HornetRosaryCannon()
        : base(1, CardType.Attack, CardRarity.Rare, TargetType.AnyEnemy, AssetEntry)
    {
    }

    protected override int BaseAmmo => 2;

    protected override int UpgradeAmmoDelta => 0;

    protected override IEnumerable<DynamicVar> RedToolVars =>
    [
        new DamageVar(BaseDamage, ValueProp.Move),
        new DynamicVar(GoldCapVarName, BaseGoldCap)
    ];

    protected override async Task OnPlayRedToolAsync(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        var owner = base.Owner;
        if (owner == null || cardPlay == null)
        {
            return;
        }

        // 《丝之歌》原版 Rosary_Cannon_Charge（6 帧 @18 FPS = 0.333s，举炮蓄力）。
        HornetCreatureVisuals.TryPlayForCreature(
            owner.Creature,
            RosaryCannonChargeAnimName,
            vfxName: null,
            sfxPath: null,
            fps: HornetCreatureVisuals.RosaryCannonFps);

        // 每一轮出牌（含【速射索】重放轮次）均正常校验金币并按至多 40(60) 金币消耗：
        // 首轮扣一次，重放轮次按当前余额再扣一次（余额不足 5 金币时本轮发射 0 发）。
        int goldCap = (int)base.DynamicVars[GoldCapVarName].BaseValue;
        int spendable = System.Math.Min(System.Math.Max(0, owner.Gold), System.Math.Max(0, goldCap));
        int spend = (spendable / GoldPerShot) * GoldPerShot;
        int shotCount = spend / GoldPerShot;

        decimal damage = base.DynamicVars.Damage.BaseValue;

        await WaitToolTimingAsync(ChargeDuration);

        // 切 Rosary_Cannon_Shoot（5 帧 @18 FPS 连射）+ tool_rosary_cannon.ogg。
        HornetCreatureVisuals.TryPlayForCreature(
            owner.Creature,
            RosaryCannonShootAnimName,
            vfxName: null,
            sfxPath: null,
            fps: HornetCreatureVisuals.RosaryCannonFps);
        HornetCombatAudio.PlaySfxIfExists(SilksongAssetPaths.ToolRosaryCannonSfx);

        // 金币不足 5 时只播举炮空响，不发射也不扣金。
        if (shotCount <= 0)
        {
            return;
        }

        await PlayerCmd.LoseGold(spend, owner, GoldLossType.Spent);

        Creature? target = cardPlay.Target;
        if (target == null)
        {
            return;
        }

        Vector2? originOpt = GetToolCastOrigin(owner.Creature);
        float cursor = 0f;
        int fired = 0;
        int landed = 0;
        while (fired < shotCount || landed < shotCount)
        {
            if (owner.Creature.IsDead)
            {
                break;
            }

            float fireTime = fired < shotCount ? fired * ShotInterval : float.MaxValue;
            float landTime = landed < shotCount ? landed * ShotInterval + ShotTravelDuration : float.MaxValue;
            if (fireTime <= landTime)
            {
                float delta = fireTime - cursor;
                if (delta > 0.001f)
                {
                    await WaitToolTimingAsync(delta);
                }

                cursor = fireTime;
                if (target.IsDead)
                {
                    break;
                }

                Vector2? targetCenterOpt = HornetCombatVfx.GetCreatureCenter(target);
                if (originOpt.HasValue && targetCenterOpt.HasValue)
                {
                    HornetCombatVfx.PlayToolRosaryShot(
                        originOpt.Value,
                        targetCenterOpt.Value,
                        travelDuration: ShotTravelDuration,
                        scale: ShotScale);
                }

                fired++;
            }
            else
            {
                float delta = landTime - cursor;
                if (delta > 0.001f)
                {
                    await WaitToolTimingAsync(delta);
                }

                cursor = landTime;
                if (target.IsDead)
                {
                    break;
                }

                await ExecuteRedToolHitAsync(this, choiceContext, cardPlay, target, damage);
                landed++;
            }
        }
    }

    protected override void OnUpgradeRedTool()
    {
        base.DynamicVars.Damage.UpgradeValueBy(1m);
        base.DynamicVars[GoldCapVarName].UpgradeValueBy(UpgradeGoldCapDelta);
    }
}
