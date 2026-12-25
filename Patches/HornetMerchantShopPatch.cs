using System;
using Godot;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Merchant;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Nodes.Screens.Shops;
using SilksongMod.Mechanics;
using SilksongMod.UI;
using STS2RitsuLib.Patching.Models;

namespace SilksongMod.Patches;

/// <summary>
/// 【忆境纪念盒 · 商店常驻购买入口】：
/// 反编译核实 <see cref="NMerchantInventory"/> 在 <c>_Ready</c> 中缓存 <c>%SlotsContainer</c> 与
/// <c>%MerchantCardRemoval</c>，且 <c>Inventory</c> 为 <see cref="MerchantInventory"/> 并公开 <c>Player</c>。
/// 在 <see cref="NMerchantInventory.Initialize"/> 与 <see cref="NMerchantInventory.Open"/> 之后，
/// 为该场景内的本地大黄蜂玩家在 <c>%SlotsContainer</c> 上挂载一个命名为
/// <see cref="HornetMemoryLocketShopButton.NodeName"/> 的常驻购买按钮（防重复创建），
/// 放置在删牌大按钮 <c>%MerchantCardRemoval</c> 正下方空闲地毯区域；
/// 按钮自身监听玩家 <c>GoldChanged</c> 并在退出场景树时自动退订。
/// </summary>
public sealed class HornetMerchantShopPatch : IPatchMethod
{
    public static string PatchId => "hornet_merchant_shop_memory_locket_button";

    public static bool IsCritical => false;

    public static string Description =>
        "Attach a persistent Memory Locket purchase button to NMerchantInventory for Hornet players";

    public static ModPatchTarget[] GetTargets()
    {
        return
        [
            new ModPatchTarget(
                typeof(NMerchantInventory),
                nameof(NMerchantInventory.Initialize),
                [typeof(MerchantInventory), typeof(MerchantDialogueSet)]),
            new ModPatchTarget(typeof(NMerchantInventory), nameof(NMerchantInventory.Open))
        ];
    }

    public static void Postfix(NMerchantInventory __instance)
    {
        try
        {
            if (__instance == null || !GodotObject.IsInstanceValid(__instance))
            {
                return;
            }

            MerchantInventory? inventory = __instance.Inventory;
            Player? player = inventory?.Player;
            if (inventory == null
                || player == null
                || inventory.IsBlitzShop
                || !LocalContext.IsMe(player)
                || !HornetCrestRules.IsHornetPlayer(player))
            {
                return;
            }

            Control? slotsContainer = __instance.GetNodeOrNull<Control>("%SlotsContainer");
            if (slotsContainer == null || !GodotObject.IsInstanceValid(slotsContainer))
            {
                return;
            }

            HornetMemoryLocketShopButton? button =
                slotsContainer.GetNodeOrNull<HornetMemoryLocketShopButton>(HornetMemoryLocketShopButton.NodeName);
            if (button == null)
            {
                button = new HornetMemoryLocketShopButton
                {
                    Name = HornetMemoryLocketShopButton.NodeName,
                };
                slotsContainer.AddChild(button);

                Control? cardRemoval = __instance.GetNodeOrNull<Control>("%MerchantCardRemoval");
                Vector2 position = cardRemoval != null
                                   && GodotObject.IsInstanceValid(cardRemoval)
                                   && cardRemoval.Size.Y > 0f
                    ? new Vector2(
                        cardRemoval.Position.X + (cardRemoval.Size.X - HornetMemoryLocketShopButton.ButtonSize.X) * 0.5f,
                        cardRemoval.Position.Y + cardRemoval.Size.Y + 8f)
                    : new Vector2(1335f, 856f);
                button.Position = position;
                button.Size = HornetMemoryLocketShopButton.ButtonSize;
            }

            button.Initialize(player);
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] 挂载商店忆境纪念盒购买按钮失败（不影响商店流程）: {ex}");
        }
    }
}
