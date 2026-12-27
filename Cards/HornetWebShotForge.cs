using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.ValueProps;
using SilksongMod.Vfx;

namespace SilksongMod.Cards;

/// <summary>
/// 红色工具「熔炉之女丝弹」（Silkshot · Forge）：罕见，1 费 / 1 灵丝 / 弹药 4(5)，攻击 / 单体；
/// 对单个敌人造成 16(20) 点伤害；打出后若仍有弹药，自动返回手牌（不设每回合回手次数上限）。
/// 原版表现：webshot_fire_quick（3 帧 @12 FPS = 0.25s，1 帧举枪 0.08s 速射）→ 0.08s 开火瞬间
/// WeaponVfx 切换 webshot_muzzle_forge（12 FPS，与本体同画布像素锁定）+ 播 tool_webshot_fire.ogg +
/// 从枪口 GetWebShotMuzzleOrigin 射出 webshot_bullet_forge（速度 45，朝右，1.35×，
/// 飞行 0.24s）→ 命中播 Bomb_Explode（20 FPS，1.2×）并结算伤害。
/// </summary>
public sealed class HornetWebShotForge : HornetWebShotCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_web_shot_forge";
    private const decimal BaseDamage = 16m;
    private const float BulletTravelDuration = 0.24f;

    public HornetWebShotForge()
        : base(1, CardRarity.Uncommon, TargetType.AnyEnemy, AssetEntry)
    {
    }

    protected override int BaseAmmo => 4;

    protected override bool ReturnsToHandWhileAmmoRemains => true;

    /// <summary>不设每回合自动回手次数上限（仍有弹药即回手；弹药耗尽后自然进入弃牌堆）。</summary>
    protected override int MaxReturnsPerTurn => int.MaxValue;

    protected override IEnumerable<DynamicVar> RedToolVars =>
    [
        new DamageVar(BaseDamage, ValueProp.Move)
    ];

    protected override async Task OnPlayRedToolAsync(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        var owner = base.Owner;
        Creature? target = cardPlay.Target;
        if (owner == null || target == null)
        {
            return;
        }

        await SpendFixedSilkOnReplayAsync(cardPlay);

        PlayWebShotQuickAnimation();

        Vector2? muzzleOpt = GetWebShotMuzzleOrigin(owner.Creature);
        Vector2? targetCenterOpt = HornetCombatVfx.GetCreatureCenter(target);

        // 1 帧举枪 0.08s 后立刻开火：WeaponVfx 枪口层 + 开火音效 + 从枪口发射重型炮弹。
        await WaitToolTimingAsync(WebShotQuickFireDelay);
        PlayWebShotWeaponLayer(WebShotMuzzleForgeAnimName, WebShotMuzzleFps);
        PlayWebShotFireSfx();
        if (muzzleOpt.HasValue)
        {
            if (targetCenterOpt.HasValue)
            {
                HornetCombatVfx.PlayToolWebShotForgeBullet(
                    muzzleOpt.Value,
                    targetCenterOpt.Value,
                    travelDuration: BulletTravelDuration,
                    scale: 1.35f,
                    impactScale: 1.2f);
            }
        }

        // 等炮弹飞行 0.24s 命中目标（总计 0.32s）后结算单体伤害。
        await WaitToolTimingAsync(BulletTravelDuration);

        await ExecuteRedToolAttackAsync(this, choiceContext, cardPlay, base.DynamicVars.Damage.BaseValue);
    }

    protected override void OnUpgradeRedTool()
    {
        base.DynamicVars.Damage.UpgradeValueBy(4m);
    }
}
