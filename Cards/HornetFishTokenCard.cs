using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models;
using SilksongMod.Mechanics;
using SilksongMod.Vfx;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Cards;

/// <summary>
/// 投线器钓出的 10 张衍生鱼牌统一抽象基类：
/// - 0 费、仅 <see cref="CardKeyword.Exhaust"/> 消耗（不带【虚无】）；<see cref="MaxUpgradeLevel"/> = 0 强制不可升级；
/// - 仅注册至原版 <see cref="MegaCrit.Sts2.Core.Models.CardPools.TokenCardPool"/>，不实现 <see cref="IHornetSlotCard"/>、
///   不带【织针】/红色工具接口；覆写 <see cref="CanBeGeneratedInCombat"/> / <see cref="CanBeGeneratedByModifiers"/> = false
///   防止进入任何随机发现 / 变形 / 修饰符随机池（仅由【投线器】显式生成）；
/// - 分档稀有度（Common / Uncommon / Rare）用于卡面白/蓝/金标题横幅与图鉴稀有度筛选；
/// - 打出时统一先由 <see cref="HornetCombatVfx.PlayFishToss"/> 播放“把对应的鱼旋转抛射扔出去”特效，
///   随后再结算各鱼牌的单一纯净效果。
/// </summary>
public abstract class HornetFishTokenCard : ModCardTemplate
{
    private readonly string _assetEntry;

    /// <summary>抛射鱼特效贴图 ID（res://silksong_mod/images/vfx/fish/{FishVfxId}.png）。</summary>
    public string FishVfxId { get; }

    protected HornetFishTokenCard(string fishId, CardType type, CardRarity rarity, TargetType target)
        : base(0, type, rarity, target, true)
    {
        FishVfxId = fishId;
        _assetEntry = $"silksong_mod_card_hornet_fish_{fishId}";
    }

    public override CardAssetProfile AssetProfile => HornetCardAssets.ProfileFor(_assetEntry);

    /// <summary>强制不可升级：战斗内外均无法升级、图鉴不显示升级预览。</summary>
    public override int MaxUpgradeLevel => 0;

    /// <summary>禁止战斗内随机生成（发现/攻击药水等）产出鱼牌；投线器通过显式 CreateCard 生成不受影响。</summary>
    public override bool CanBeGeneratedInCombat => false;

    /// <summary>禁止修饰符等随机池产出鱼牌。</summary>
    public override bool CanBeGeneratedByModifiers => false;

    /// <summary>仅消耗，不带虚无。</summary>
    public override IEnumerable<CardKeyword> CanonicalKeywords =>
    [
        CardKeyword.Exhaust
    ];

    /// <summary>该鱼是否抛向敌方（true：碎甲鳍/酸涎飞蚋幼虫/盐海胆；false：自身增益鱼）。</summary>
    protected virtual bool TossTargetsEnemies => false;

    /// <summary>子类专属悬停提示（消耗关键词由基类统一追加）。</summary>
    protected virtual IEnumerable<IHoverTip> ExtraFishHoverTips => [];

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
        HornetHoverTips.Combine(
            base.AdditionalHoverTips,
            ExtraFishHoverTips,
            HoverTipFactory.FromKeyword(CardKeyword.Exhaust));

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        var owner = base.Owner;
        ICombatState? combatState = base.CombatState;
        if (owner?.Creature == null || combatState == null || owner.Creature.IsDead)
        {
            return;
        }

        Vector2? targetCenter = null;
        if (TossTargetsEnemies)
        {
            if (cardPlay?.Target != null)
            {
                targetCenter = HornetCombatVfx.GetCreatureCenter(cardPlay.Target);
            }

            if (!targetCenter.HasValue)
            {
                targetCenter = HornetCombatVfx.GetEnemySideCenter(combatState);
            }
        }

        float tossDuration = HornetCombatVfx.PlayFishToss(
            FishVfxId,
            TossTargetsEnemies,
            owner.Creature,
            targetCenter);

        if (tossDuration > 0f)
        {
            await Cmd.CustomScaledWait(tossDuration * 0.82f, tossDuration);
        }

        if (owner.Creature.IsDead || CombatManager.Instance.IsOverOrEnding)
        {
            return;
        }

        await ExecuteFishEffectAsync(choiceContext, cardPlay!);
    }

    /// <summary>抛射特效落点/绽放后结算该鱼牌唯一效果。</summary>
    protected abstract Task ExecuteFishEffectAsync(PlayerChoiceContext choiceContext, CardPlay cardPlay);
}
