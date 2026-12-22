using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using SilksongMod.Mechanics;
using SilksongMod.Relics;
using STS2RitsuLib.Ui.Shell;
using STS2RitsuLib.Ui.Toast;

namespace SilksongMod.UI;

/// <summary>
/// 【织者纺锤】非战斗右键菜单：「纹章切换与四色【织入】插槽管理」（严格独立于小黄蜂纹章菜单）：
/// - 使用 RitsuLib 主题模态弹窗 <see cref="RitsuModalHost.OpenCustom"/>，自带走点/遮罩/Esc 关闭；
/// - 支持查看并切换已持有的纹章（切换时保留各纹章独立槽位记忆）；
/// - 查看当前纹章四色插槽（已解锁 / 锁定灰槽 / 已织入卡名），点击空槽从牌组对应颜色候选中插入，
///   同名卡按 ModelId 去重显示并标注持有张数；点击已织入卡可卸下；
/// - 战斗与事件战斗中严禁打开（由右键筛选、菜单内部与 Toast 三重拦截）。
/// </summary>
public static class HornetCrestMenu
{
    private const string LocTable = "relics";
    private const string KeyPrefix = "SILKSONG_MOD_UI_HORNET_CREST_MENU.";

    public static void ShowCombatBlockedToast()
    {
        try
        {
            RitsuToastService.ShowWarning(
                Loc("combat_blocked_body"),
                Loc("combat_blocked_title"));
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] 显示大黄蜂纹章菜单战斗禁用提示失败（已忽略）: {ex.Message}");
        }
    }

    /// <summary>打开大黄蜂纹章切换与四色插槽管理弹窗（仅本地玩家、非战斗时间）。</summary>
    public static void Open(Player? player)
    {
        if (player == null || !HornetCrestRules.IsHornetPlayer(player))
        {
            return;
        }

        if (CombatManager.Instance.IsInProgress)
        {
            ShowCombatBlockedToast();
            return;
        }

        Node? parent = (Node?)NRun.Instance?.GlobalUi ?? (Node?)NRun.Instance ?? (Node?)NGame.Instance;
        if (parent == null || !GodotObject.IsInstanceValid(parent) || !parent.IsInsideTree())
        {
            return;
        }

        Viewport? viewport = parent.GetViewport();
        if (viewport == null || RitsuModalHost.HasActiveModal(viewport))
        {
            return;
        }

        try
        {
            HornetCrestRules.SyncPlayerCrestState(player);
            var options = new RitsuModalOptions
            {
                Title = Loc("title"),
                MinimumContentSize = new Vector2(560f, 0f),
                DismissOnEscape = true,
                DismissOnBackdropClick = true,
            };

            RitsuModalHost.OpenCustom(parent, options, (VBoxContainer content, RitsuModalDialog dialog) =>
            {
                ScrollContainer scroll = new()
                {
                    CustomMinimumSize = new Vector2(540f, 560f),
                    SizeFlagsVertical = Control.SizeFlags.ExpandFill,
                };
                content.AddChild(scroll);

                VBoxContainer root = new()
                {
                    SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                };
                scroll.AddChild(root);

                PopulateMenu(root, dialog, player);

                Button closeButton = new()
                {
                    Text = Loc("close"),
                    CustomMinimumSize = new Vector2(0f, 38f),
                };
                closeButton.Pressed += () => dialog.Close();
                content.AddChild(closeButton);
            });
        }
        catch (Exception ex)
        {
            Log.Warn($"[SilksongMod] 打开大黄蜂纹章菜单失败（不影响游戏流程）: {ex}");
        }
    }

    private static void PopulateMenu(VBoxContainer root, RitsuModalDialog dialog, Player player)
    {
        foreach (Node child in root.GetChildren().ToList())
        {
            root.RemoveChild(child);
            child.QueueFree();
        }

        HornetCrestRules.SyncPlayerCrestState(player);

        WeaverSpindle? spindle = player.GetRelic<WeaverSpindle>();
        List<HornetCrestRelic> crests = player.Relics.OfType<HornetCrestRelic>().ToList();
        Type activeType = spindle != null ? spindle.ActiveCrestType : typeof(HornetHunterCrest);
        HornetCrestRelic? activeCrest = crests.FirstOrDefault(c => c.GetType() == activeType)
                                        ?? crests.FirstOrDefault();

        // ===== 纹章切换区 =====
        AddHeader(root, Loc("section_switch"));
        if (crests.Count <= 1)
        {
            AddText(root, Loc("no_other_crest"), dim: true);
        }

        foreach (HornetCrestRelic crest in crests)
        {
            bool isActive = ReferenceEquals(crest, activeCrest);
            string crestTitle = crest.Title.GetFormattedText();
            string buttonText = isActive
                ? $"{crestTitle} → {crestTitle}{Loc("current_tag")}"
                : $"{Loc("switch_to_prefix")}{crestTitle}";
            AddButton(root, buttonText, () =>
            {
                if (!isActive && spindle != null)
                {
                    spindle.TrySwitchActiveCrest(player, crest);
                }
                else
                {
                    HornetCrestRules.SyncPlayerCrestState(player);
                }

                PopulateMenu(root, dialog, player);
            });
        }

        // ===== 当前纹章四色插槽区 =====
        if (activeCrest == null)
        {
            AddText(root, Loc("no_active_crest"), dim: true);
            AddCloseButton(root, dialog);
            return;
        }

        string activeTitle = activeCrest.Title.GetFormattedText();
        AddHeader(root, $"{Loc("section_current_prefix")}{activeTitle}");
        AddText(root, Loc("slot_hint"), dim: true);

        foreach (HornetSlotColor color in HornetCrestRules.SlotColors)
        {
            int total = activeCrest.GetTotalSlots(color);
            int unlocked = activeCrest.GetUnlockedCount(color);
            AddLabel(root, $"{ColorName(color)}（{Loc("unlocked_prefix")}{unlocked}/{total}）");
            AddText(root, $"    {ColorEffectText(color)}", dim: true);

            List<(string CardId, string Title, int Count)> candidates = GetEquippableCandidates(player, activeCrest, color);
            bool hasEmptyUnlockedSlot = false;
            for (int slot = 0; slot < total; slot++)
            {
                if (slot >= unlocked)
                {
                    AddText(root, $"    {slot + 1}. [{Loc("slot_locked")}]", dim: true);
                    continue;
                }

                string? equippedId = activeCrest.GetEquippedCardId(color, slot);
                if (!string.IsNullOrEmpty(equippedId))
                {
                    string cardTitle = ResolveCardTitle(player, equippedId);
                    AddText(root, $"    {slot + 1}. {Loc("slot_equipped_prefix")}{cardTitle}");
                    int slotIndex = slot;
                    AddButton(root, $"    {Loc("unequip")}（{cardTitle}）", () =>
                    {
                        activeCrest.TryUnequipSlot(player, color, slotIndex);
                        PopulateMenu(root, dialog, player);
                    });
                    continue;
                }

                hasEmptyUnlockedSlot = true;
                AddText(root, $"    {slot + 1}. {Loc("slot_empty")}", dim: true);
            }

            if (hasEmptyUnlockedSlot)
            {
                if (candidates.Count == 0)
                {
                    AddText(root, $"    {Loc("no_equippable")}", dim: true);
                }
                else
                {
                    foreach ((string cardId, string title, int count) in candidates)
                    {
                        string targetCardId = cardId;
                        HornetSlotColor targetColor = color;
                        string countSuffix = count > 1 ? $" ×{count}" : string.Empty;
                        AddButton(root, $"    {Loc("equip_prefix")}{title}{countSuffix}", () =>
                        {
                            CardModel? deckCard = FindDeckCard(player, targetCardId);
                            if (deckCard != null)
                            {
                                activeCrest.TryEquipCard(player, targetColor, deckCard);
                            }

                            PopulateMenu(root, dialog, player);
                        });
                    }
                }
            }
        }

        AddCloseButton(root, dialog);

        List<Control> focusOrder = root.GetChildren().OfType<Button>().Cast<Control>().ToList();
        if (focusOrder.Count > 0)
        {
            dialog.WireFocusOrder(focusOrder);
        }
    }

    private static void AddCloseButton(VBoxContainer root, RitsuModalDialog dialog)
    {
        AddButton(root, Loc("close"), () => dialog.Close());
    }

    /// <summary>按 ModelId 去重收集牌组中对应颜色且尚未织入的候选卡，并统计持有张数（确定性牌组顺序）。</summary>
    private static List<(string CardId, string Title, int Count)> GetEquippableCandidates(
        Player player,
        HornetCrestRelic crest,
        HornetSlotColor color)
    {
        List<(string CardId, string Title, int Count)> result = [];
        Dictionary<string, int> indexById = new(StringComparer.Ordinal);
        foreach (CardModel card in player.Deck.Cards)
        {
            if (card == null || !HornetCrestRules.IsCardColor(card, color))
            {
                continue;
            }

            string cardId = card.Id.Entry;
            if (crest.IsCardEquipped(cardId))
            {
                continue;
            }

            if (indexById.TryGetValue(cardId, out int existingIndex))
            {
                var entry = result[existingIndex];
                result[existingIndex] = (entry.CardId, entry.Title, entry.Count + 1);
            }
            else
            {
                indexById[cardId] = result.Count;
                result.Add((cardId, card.Title, 1));
            }
        }

        return result;
    }

    private static CardModel? FindDeckCard(Player player, string cardIdEntry)
    {
        foreach (CardModel card in player.Deck.Cards)
        {
            if (card != null && string.Equals(card.Id.Entry, cardIdEntry, StringComparison.Ordinal))
            {
                return card;
            }
        }

        return null;
    }

    private static string ResolveCardTitle(Player player, string cardIdEntry)
    {
        foreach (CardModel card in player.Deck.Cards)
        {
            if (card != null && string.Equals(card.Id.Entry, cardIdEntry, StringComparison.Ordinal))
            {
                return card.Title;
            }
        }

        return cardIdEntry;
    }

    private static string ColorName(HornetSlotColor color)
    {
        return color switch
        {
            HornetSlotColor.White => Loc("color_white"),
            HornetSlotColor.Red => Loc("color_red"),
            HornetSlotColor.Blue => Loc("color_blue"),
            HornetSlotColor.Yellow => Loc("color_yellow"),
            _ => color.ToString(),
        };
    }

    private static string ColorEffectText(HornetSlotColor color)
    {
        return color switch
        {
            HornetSlotColor.White => Loc("effect_white"),
            HornetSlotColor.Red => Loc("effect_red"),
            HornetSlotColor.Blue => Loc("effect_blue"),
            HornetSlotColor.Yellow => Loc("effect_yellow"),
            _ => string.Empty,
        };
    }

    private static void AddHeader(VBoxContainer root, string text)
    {
        Label label = new()
        {
            Text = text,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(0f, 32f),
        };
        root.AddChild(label);
    }

    private static void AddLabel(VBoxContainer root, string text)
    {
        Label label = new()
        {
            Text = text,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        root.AddChild(label);
    }

    private static void AddText(VBoxContainer root, string text, bool dim = false)
    {
        Label label = new()
        {
            Text = text,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        if (dim)
        {
            label.Modulate = new Color(0.78f, 0.78f, 0.78f, 1f);
        }

        root.AddChild(label);
    }

    private static Button AddButton(VBoxContainer root, string text, Action onPressed)
    {
        Button button = new()
        {
            Text = text,
            CustomMinimumSize = new Vector2(0f, 34f),
        };
        button.Pressed += onPressed;
        root.AddChild(button);
        return button;
    }

    private static string Loc(string suffix)
    {
        try
        {
            string? text = new LocString(LocTable, KeyPrefix + suffix).GetFormattedText();
            return string.IsNullOrEmpty(text) ? KeyPrefix + suffix : text;
        }
        catch (Exception)
        {
            return KeyPrefix + suffix;
        }
    }
}
