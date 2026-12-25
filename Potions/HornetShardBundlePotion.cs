using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Potions;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using SilksongMod.Assets;
using SilksongMod.Cards;
using STS2RitsuLib.Scaffolding.Content;

namespace SilksongMod.Potions;

/// <summary>
/// 大黄蜂专属药水「碎片包」（Shard Bundle）：普通，仅战斗中使用（<see cref="PotionUsage.CombatOnly"/>），目标自身。
/// 收集持有者手牌、抽牌堆、弃牌堆中全部 <see cref="HornetRedToolCard"/>（确定性顺序：手牌 → 抽牌堆 → 弃牌堆）；
/// 若整场战斗三堆中无任何红色工具则安全无事返回；否则通过原生选牌网格
/// <see cref="CardSelectCmd.FromSimpleGrid"/> 选择 1 张，并调用其满弹接口 <see cref="HornetRedToolCard.RefillAmmoFull"/> 将弹药装满。
/// </summary>
public sealed class HornetShardBundlePotion : ModPotionTemplate
{
    private const string AssetStem = "silksong_mod_potion_hornet_shard_bundle";

    private static readonly PileType[] SearchPileOrder =
    [
        PileType.Hand,
        PileType.Draw,
        PileType.Discard,
    ];

    public override PotionRarity Rarity => PotionRarity.Common;

    public override PotionUsage Usage => PotionUsage.CombatOnly;

    public override TargetType TargetType => TargetType.Self;

    public override PotionAssetProfile AssetProfile => new(
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.PotionTexture(AssetStem),
            SilksongAssetPaths.VanillaPotionIconPlaceholder),
        SilksongAssetPaths.ExistsOrPlaceholder(
            SilksongAssetPaths.PotionOutlineTexture(AssetStem),
            SilksongAssetPaths.VanillaPotionIconPlaceholder));

    protected override async Task OnUse(PlayerChoiceContext choiceContext, Creature? target)
    {
        Player? owner = base.Owner;
        if (owner?.Creature == null || owner.PlayerCombatState == null)
        {
            return;
        }

        List<CardModel> candidates = [];
        foreach (PileType pileType in SearchPileOrder)
        {
            CardPile? pile = CardPile.Get(pileType, owner);
            if (pile == null)
            {
                continue;
            }

            foreach (CardModel card in pile.Cards)
            {
                if (card is HornetRedToolCard tool
                    && tool.IsMutable
                    && ReferenceEquals(tool.Owner, owner))
                {
                    candidates.Add(tool);
                }
            }
        }

        if (candidates.Count == 0)
        {
            return;
        }

        IEnumerable<CardModel> selected = await CardSelectCmd.FromSimpleGrid(
            choiceContext,
            candidates,
            owner,
            new CardSelectorPrefs(base.SelectionScreenPrompt, 1));

        CardModel? chosen = selected.FirstOrDefault();
        if (chosen is HornetRedToolCard chosenTool)
        {
            chosenTool.RefillAmmoFull();
        }
    }
}
