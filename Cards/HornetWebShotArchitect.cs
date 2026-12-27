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
/// 红色工具「建筑师丝弹」（Silkshot · Architect）：罕见，0 费 / 1 灵丝 / 弹药 2(3)，攻击 / 单体；
/// 对单个敌人造成 4(6) 点伤害 3 次。
/// 原版表现：webshot_fire_quick（3 帧 @12 FPS = 0.25s，1 帧举枪 0.08s 速射三连发）→ 0.08s 开火瞬间
/// WeaponVfx 切换 webshot_muzzle_architect（12 FPS，与本体同画布像素锁定）+ 播 tool_webshot_fire.ogg +
/// 从枪口 GetWebShotMuzzleOrigin 错开 0.08s 连续射出 3 发
/// webshot_bullet_architect（朝右，1.30×，每发飞行 0.20s）并同步结算 3 段伤害。
/// </summary>
public sealed class HornetWebShotArchitect : HornetWebShotCard
{
    private const string AssetEntry = "silksong_mod_card_hornet_web_shot_architect";
    private const int HitCount = 3;
    private const decimal BaseDamage = 4m;
    private const float BulletTravelDuration = 0.20f;
    private const float ShotInterval = 0.08f;

    public HornetWebShotArchitect()
        : base(0, CardRarity.Uncommon, TargetType.AnyEnemy, AssetEntry)
    {
    }

    protected override int BaseAmmo => 2;

    protected override IEnumerable<DynamicVar> RedToolVars =>
    [
        new DamageVar(BaseDamage, ValueProp.Move),
        new RepeatVar(HitCount)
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

        int repeats = base.DynamicVars.Repeat.IntValue;
        decimal damage = base.DynamicVars.Damage.BaseValue;
        Vector2? muzzleOpt = GetWebShotMuzzleOrigin(owner.Creature);
        Vector2? targetCenterOpt = HornetCombatVfx.GetCreatureCenter(target);

        // 1 帧举枪 0.08s 后立刻开火：WeaponVfx 枪口层 + 开火音效 + 从枪口错开 0.08s 三连射。
        await WaitToolTimingAsync(WebShotQuickFireDelay);
        PlayWebShotWeaponLayer(WebShotMuzzleArchitectAnimName, WebShotMuzzleFps);
        PlayWebShotFireSfx();
        if (muzzleOpt.HasValue)
        {
            if (targetCenterOpt.HasValue)
            {
                HornetCombatVfx.PlayToolWebShotArchitectVolley(
                    muzzleOpt.Value,
                    targetCenterOpt.Value,
                    count: repeats,
                    travelDuration: BulletTravelDuration,
                    scale: 1.30f,
                    stagger: ShotInterval);
            }
        }

        // 第 1 发抵达（0.28s）结算第 1 段，之后每 0.08s 结算后续各段（0.36s / 0.44s）。
        for (int i = 0; i < repeats; i++)
        {
            await WaitToolTimingAsync(i == 0 ? BulletTravelDuration : ShotInterval);
            if (target.IsDead)
            {
                break;
            }

            await ExecuteRedToolHitAsync(this, choiceContext, cardPlay, target, damage);
        }
    }

    protected override void OnUpgradeRedTool()
    {
        base.DynamicVars.Damage.UpgradeValueBy(2m);
    }
}
