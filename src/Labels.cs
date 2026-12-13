// Dota 设置同步 —— what is left out of the comparison (things Dota changes by itself), and Chinese names for what is shown.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

static class Labels
{
    // ------------------------------------------------------------------ left out: Dota keeps these up to date by itself
    static readonly HashSet<string> IgnoredConvars = new HashSet<string>(new[] {
        "name", "skill", "dota_active_play_section_new", "dota_client_first_session", "dota_conduct_scorecard_latest_ack_seq_num",
        "dota_dashboard_launch_count", "dota_featured_game_mode_splash_time", "dota_highest_seen_item_id", "dota_last_acknowledged_plus_status",
        "dota_last_event_id", "dota_minimap_options_migrated", "dota_splash_ad_acknowledged_id", "overwatch_help_shown_once",
        "treasure_escalating_rares_popup_seen", "hud_river_vial_ui_expanded", "dota_ui_armory_is_category_view", "hero_grid_selected_config",
        "hero_grid_selected_rank_tier", "dota_quest_selected", "dota_quest_challenge_selected", "dota_bot_difficulty_mask", "dota_bot_script_index_mask",
        "dota_custom_game_difficulty_mask", "dota_custom_game_difficulty_extra_mask_high", "dota_custom_game_difficulty_extra_mask_low",
        "dota_global_item_shuffle_enabled_slots", "dota_global_item_shuffle_enabled_slots_upconverted", "dota_profile_battle_report_stats_columns",
        "dota_profile_battle_report_stats_match_columns", "dota_collapsed_bundled_item_list", "dota_collapsed_new_item_list",
        "dota_collapsed_recent_item_list", "dota_new_player", "dota_new_player_pool_matches_played", "dota_new_player_seen_learn_tab",
        "dota_turbo_matches_played", "dota_custom_games_overview_sort_mode_mode", "dota_crate_treasure_use_alt_listview", "dota_spectator_pin_open",
    });
    static readonly Regex IgnoredPattern = new Regex(@"^ti\d+_|tutorial|_seen|seen_|_count$|matches_played|claim_bucket|survivors|dark_carnival|dont_show|dismissed|_acknowledged_id|_shown_once|_migrated$");
    static readonly HashSet<string> KeptConvars = new HashSet<string>(new[] { "dota_default_spoilers_blocked", "dota_disable_acknowledged_item_auto_equip" });

    public static bool Ignored(Group g, string path)
    {
        var p = path.Split(Kv.Sep);
        if (g.Id == "hotkeys") return p.Length == 2 && (p[1] == "Version" || p[1] == "AlgorithmicUpdateVersion");
        if (g.Id == "convars")
        {
            string name = p[p.Length - 1];
            if (KeptConvars.Contains(name)) return false;
            return IgnoredConvars.Contains(name) || IgnoredPattern.IsMatch(name);
        }
        return false;
    }

    // ------------------------------------------------------------------ one difference, with names to show
    public static Diff Make(Group g, string path, string cur, string std)
    {
        var d = new Diff { G = g, Path = path, Cur = cur, Std = std, Tip = path.Replace(Kv.Sep, '/').Replace(Kv.Nth, '#') };
        var p = path.Split(Kv.Sep).Select(Seg).ToArray();
        string kind = "";
        if (g.Id == "hotkeys") kind = Hotkey(d, p);
        else if (g.Id == "binds") { d.Section = "按键绑定"; d.Label = "按键 " + p[p.Length - 1]; }
        else if (g.Id == "convars") { d.Section = "游戏设置"; d.Label = Convar(p[p.Length - 1]); kind = "convar"; }
        else { d.Section = g.Title; d.Label = string.Join(" · ", p); }
        d.CurShow = Show(cur, kind);
        d.StdShow = Show(std, kind);
        return d;
    }

    public static Diff Whole(Group g, bool accountHasIt)
    {
        return new Diff { G = g, Path = "", Section = g.Title, Label = g.Title + "（整个文件）", Tip = g.Copies[0],
            CurShow = accountHasIt ? "和标准不一样" : "没有这个文件", StdShow = "标准里的" };
    }

    static string Seg(string s)
    {
        int cut = s.IndexOf(Kv.Nth);
        return cut < 0 ? s : s.Substring(0, cut) + "（第" + s.Substring(cut + 1) + "个）";
    }

    static string Show(string v, string kind)
    {
        if (v == null) return "没有这项";
        if (v.Length == 0) return "空";
        if (kind == "mode")
        {
            if (v == "-1") return "默认";
            if (v == "0") return "普通施法";
            if (v == "1") return "快速施法";
            return "方式 " + v;
        }
        if (kind == "switch" || kind == "convar")
        {
            if (v == "true" || (kind == "switch" && v == "1")) return "开";
            if (v == "false" || (kind == "switch" && v == "0")) return "关";
        }
        if (kind == "modifier" && v == "None") return "无";
        return v;
    }

    // ------------------------------------------------------------------ hotkeys (dotakeys_personal.lst)
    static string Hotkey(Diff d, string[] p)
    {
        // p[0] is "KeyBindings"
        if (p.Length == 2)
        {
            d.Section = "热键 · 总开关";
            string n;
            d.Label = TopNames.TryGetValue(p[1], out n) ? n : p[1];
            return p[1] == "Name" ? "" : "switch";
        }
        string field = p[p.Length - 1];
        if (p[1] == "Keys" && p.Length == 4)
        {
            d.Section = "热键";
            d.Label = Binding(p[2]) + " · " + Field(field, p[2]);
            return FieldKind(field, p[2]);
        }
        if (p[1] == "Items" && p.Length == 4)
        {
            d.Section = "热键 · 物品施法方式";
            d.Label = Strip(p[2], "item_") + (field == "Mode" ? "" : " · " + Field(field, "Inventory"));
            return FieldKind(field, "Inventory");
        }
        if (p[1] == "Units" && p.Length == 5)
        {
            d.Section = "热键 · 英雄单独设置";
            d.Row = "units" + Kv.Sep + p[2];
            d.RowLabel = Strip(p[2], "npc_dota_hero_").Replace("npc_dota_", "");
            d.Label = Binding(p[3]) + " · " + Field(field, p[3]);
            return FieldKind(field, p[3]);
        }
        d.Section = "热键";
        d.Label = string.Join(" · ", p.Skip(1));
        return "";
    }

    static string Strip(string s, string prefix) { return s.StartsWith(prefix) ? s.Substring(prefix.Length) : s; }

    static bool IsCast(string binding)
    {
        return binding.StartsWith("Ability") || binding.StartsWith("Inventory") || binding.StartsWith("Talent") || binding.StartsWith("NeutralItemSelect");
    }

    static string Field(string f, string binding)
    {
        if (f == "Key") return "按键";
        if (f == "Mode") return IsCast(binding) ? "施法方式" : "模式";
        if (f == "Modifier") return "组合键";
        return f;
    }

    static string FieldKind(string f, string binding)
    {
        if (f == "Mode" && IsCast(binding)) return "mode";
        if (f == "Modifier" || f == "ChannelCancel") return "modifier";
        return "";
    }

    static readonly Dictionary<string, string> TopNames = new Dictionary<string, string> {
        { "Name", "热键方案名" }, { "UseHeroBindings", "按英雄用不同热键" }, { "PerUnitKeybinds", "单位单独热键" },
        { "LinkPlayerToSpectator", "观战和游戏用同一套热键" },
    };

    static readonly Dictionary<string, string> BindingNames = new Dictionary<string, string> {
        { "AbilityPrimary1", "技能1" }, { "AbilityPrimary2", "技能2" }, { "AbilityPrimary3", "技能3" },
        { "AbilitySecondary1", "技能4" }, { "AbilitySecondary2", "技能5" }, { "AbilityUltimate", "大招" },
        { "Inventory1", "物品格1" }, { "Inventory2", "物品格2" }, { "Inventory3", "物品格3" },
        { "Inventory4", "物品格4" }, { "Inventory5", "物品格5" }, { "Inventory6", "物品格6" },
        { "InventoryTP", "回城卷轴格" }, { "InventoryNeutral", "中立物品格" },
        { "CameraUp", "镜头上移" }, { "CameraDown", "镜头下移" }, { "CameraLeft", "镜头左移" }, { "CameraRight", "镜头右移" },
        { "CameraGrip", "拖动镜头" }, { "CameraZoomIn", "镜头拉近" }, { "CameraZoomOut", "镜头拉远" },
        { "CameraSavedPosition1", "镜头存储位置1" }, { "CameraSavedPosition2", "镜头存储位置2" },
        { "HeroAttack", "攻击" }, { "HeroMove", "移动" }, { "HeroStop", "停止" }, { "HeroHold", "原地待命" },
        { "HeroSelect", "选择英雄" }, { "HeroTaunt", "嘲讽" }, { "HeroMoveDirection", "朝方向移动" },
        { "SelectAll", "选择所有单位" }, { "SelectAllOthers", "选择其他单位" }, { "ControlGroupCycle", "切换编队" },
        { "CourierSelect", "选择信使" }, { "CourierDeliver", "信使运送物品" }, { "CourierBurst", "信使加速" },
        { "LearnAbilities", "学习技能" }, { "TalentUpgradeStatLeft", "天赋（左）" }, { "TalentUpgradeStatRight", "天赋（右）" },
        { "TalentUpgradeAttribute", "天赋（属性）" },
        { "ShopToggle", "打开商店" }, { "PurchaseQuickbuy", "购买快速购买栏" }, { "PurchaseSticky", "购买固定栏物品" },
        { "ScoreboardToggle", "计分板" }, { "ActivateGlyph", "防御符文" }, { "ActivateRadar", "扫描" },
        { "ChatTeam", "队伍聊天" }, { "ChatTeam2", "队伍聊天（第二个键）" }, { "ChatGlobal", "全体聊天" }, { "ChatGlobal2", "全体聊天（第二个键）" },
        { "ChatWheel", "聊天轮盘" }, { "HeroChatWheel", "英雄聊天轮盘" }, { "ChatVoiceTeam", "队伍语音" }, { "ChatVoiceParty", "组队语音" },
        { "CombatLogToggle", "战斗记录" }, { "Console", "控制台" }, { "Pause", "暂停" }, { "Escape", "取消（Esc）" },
        { "ScreenshotSettings", "截图" }, { "InspectHeroInWorld", "查看英雄" }, { "RecentEvent", "跳到最近事件" },
        { "OverlayMapInputKey", "叠加小地图（按住）" }, { "OverlayMapToggle", "叠加小地图（切换）" },
    };

    static readonly string[][] Suffixes = {
        new[] { "QuickAutoCast", "（快速自动施法）" }, new[] { "AutoCastAlternate2", "（自动施法·第二个键）" },
        new[] { "QuickCast", "（快速施法）" }, new[] { "AutoCast", "（自动施法）" },
    };

    static string Binding(string b)
    {
        string suffix = "";
        foreach (var s in Suffixes)
            if (b.EndsWith(s[0]) && b.Length > s[0].Length) { suffix = s[1]; b = b.Substring(0, b.Length - s[0].Length); break; }
        string name;
        if (BindingNames.TryGetValue(b, out name)) return name + suffix;
        Match m;
        if ((m = Regex.Match(b, @"^ControlGroup(\d+)$")).Success) return "编队" + m.Groups[1].Value + suffix;
        if ((m = Regex.Match(b, @"^ShopSlot(\d+)$")).Success) return "商店格" + m.Groups[1].Value + suffix;
        if ((m = Regex.Match(b, @"^NeutralItemSelect(\d+)$")).Success) return "中立物品选项" + m.Groups[1].Value + suffix;
        if (b.StartsWith("ShopTab")) return "商店分页 " + b.Substring(7) + suffix;
        if (b.StartsWith("Spectator")) return "观战 " + b.Substring(9).TrimStart('_') + suffix;
        return b + suffix;
    }

    // ------------------------------------------------------------------ game settings (user_convars.vcfg)
    static readonly Dictionary<string, string> ConvarNames = new Dictionary<string, string> {
        { "dota_camera_speed", "镜头移动速度" }, { "dota_camera_accelerate", "镜头加速" }, { "dota_camera_disable_zoom", "禁止镜头缩放" },
        { "dota_camera_reverse", "反向拖动镜头" }, { "dota_camera_deatheffect", "死亡时画面变灰" }, { "dota_reset_camera_on_spawn", "复活时镜头回到英雄" },
        { "dota_screen_shake", "屏幕震动" }, { "dota_leftclick_cameragrip_new", "左键拖动镜头" }, { "dota_camera_dotatv_smooth_drag", "观战平滑拖动镜头" },
        { "dota_ability_quick_cast", "快速施法" }, { "dota_quickcast_onkeydown", "按下按键就施法" }, { "dota_ability_legacy_mode_quick_cast", "传统键位快速施法" },
        { "dota_ability_self_cast_timeout", "双击自我施法的间隔" }, { "dota_smart_doubletap", "智能双击" }, { "dota_item_double_tap_self_cast", "双击物品对自己施放" },
        { "dota_enable_direct_quickcast_bindings", "直接快速施法热键" }, { "dota_show_range_finder_on_quickcast_down", "按住快速施法键显示范围" },
        { "dota_enable_range_finder", "显示施法距离" }, { "dota_ability_use_original_cast_mode_for_stolen_spell", "偷来的技能用原施法方式" },
        { "dota_force_right_click_attack", "右键强制攻击" }, { "dota_player_auto_repeat_right_mouse", "按住右键连续下指令" },
        { "dota_player_units_auto_attack_mode", "英雄自动攻击" }, { "dota_summoned_units_auto_attack_mode_2", "召唤单位自动攻击" },
        { "dota_player_teleport_requires_halt", "传送需要停止指令才打断" }, { "dota_player_channels_require_stop", "持续施法需要停止指令才打断" },
        { "dota_player_interaction_channels_require_stop", "交互持续施法需要停止指令才打断" }, { "dota_player_add_summoned_to_selection", "召唤单位加入选择" },
        { "dota_player_multipler_orders", "多单位同时下指令" }, { "dota_player_selection_cycle_ignores_groups", "切换选择时跳过编队" },
        { "dota_disable_autoattack_during_stop", "停止后不自动攻击" }, { "dota_toggle_autoattack_automatically_during_orders", "下指令时自动切换自动攻击" },
        { "dota_continue_click_movement_after_cast_cancel", "取消施法后继续移动" }, { "dota_settings_quick_move", "快速移动" },
        { "dota_settings_quick_target_attack", "快速攻击" }, { "dota_settings_targeted_attack_move", "攻击移动指定目标" },
        { "dota_selection_groups", "选择组" }, { "dota_hud_flip", "小地图放右边" }, { "dota_hud_extra_large_minimap", "超大小地图" },
        { "dota_hud_colorblind", "色盲模式" }, { "dota_hud_netgraph", "显示网络信息" }, { "dota_hud_disable_damage_numbers", "不显示伤害数字" },
        { "dota_hud_queued_orders_enable", "显示排队的指令" }, { "dota_hud_show_minimal_shop", "精简商店" }, { "dota_hud_contextual_tips_disable", "关闭情景提示" },
        { "dota_hud_healthbar_disable_status_display", "血条不显示状态" }, { "dota_hud_healthbar_local_player_high_visibility", "自己的血条更醒目" },
        { "dota_hud_enable_dispel_effect", "驱散效果" }, { "dota_health_bar_healing_effect", "血条回血效果" }, { "dota_health_bar_hurt_effect", "血条受伤效果" },
        { "dota_minimap_hero_size", "小地图英雄图标大小" }, { "dota_minimap_show_hero_icon", "小地图显示英雄图标" }, { "dota_minimap_always_draw_hero_icons", "小地图总是显示英雄图标" },
        { "dota_minimap_simple_background", "小地图简单背景" }, { "dota_minimap_simple_colors", "小地图简单颜色" }, { "dota_minimap_hide_background", "小地图隐藏背景" },
        { "dota_minimap_misclick_time", "小地图防误点时间" }, { "dota_hero_overhead_names", "英雄头顶显示名字" },
        { "dota_courier_autodeliver", "信使自动送物品" }, { "dota_auto_courier_auto_burst", "信使自动加速" }, { "dota_turbo_courier_default_auto_deliver", "加速模式信使自动送" },
        { "dota_auto_courier_deliver_visible_only", "信使只在看得到时自动送" },
        { "dota_shop_force_hotkeys", "商店总是用热键" }, { "dota_shop_allow_hotkeys_on_shift", "按住 Shift 用商店热键" }, { "dota_shop_search_autofocus", "打开商店时聚焦搜索框" },
        { "dota_quickbuy_rightclick_marksforbuy", "右键快速购买栏标记购买" }, { "dota_auto_mark_for_buy", "自动标记购买" },
        { "dota_shop_mark_for_buy_secret_shop_item", "标记神秘商店物品" }, { "dota_show_popular_items", "显示热门物品" },
        { "dota_help_tips_enabled", "帮助提示" }, { "dota_disable_showing_tooltips", "不显示工具提示" }, { "dota_hide_tips_on_loading_screens", "加载画面不显示提示" },
        { "dota_chat_allow_global", "允许全体聊天" }, { "dota_chat_enable_whispers", "允许私聊" }, { "dota_ignore_invites", "忽略邀请" },
        { "dota_ignore_nonfriend_invites", "忽略非好友邀请" }, { "dota_guild_ignore_invites", "忽略战队邀请" }, { "dota_guild_ignore_nonfriend_invites", "忽略非好友战队邀请" },
        { "dota_anonymous_mode", "匿名模式" }, { "dota_always_show_hero_finder", "总是显示英雄指示器" }, { "dota_show_hero_finder", "显示英雄指示器" },
        { "dota_draw_simple_selection_box", "简单选择框" }, { "dota_ping_menu_delay", "信号轮盘延迟" }, { "dota_alt_shows_tower_attack_range", "Alt 显示防御塔范围" },
        { "dota_alt_shows_neutral_spawn_boxes", "Alt 显示野怪刷新区" }, { "dota_alt_right_range_hint", "Alt+右键显示攻击距离" },
        { "dota_player_item_label_alt_delay", "Alt 显示物品名的延迟" }, { "dota_force_default_death_stinger", "默认死亡音效" }, { "dota_force_default_respawn_stinger", "默认复活音效" },
        { "dota_default_spoilers_blocked", "屏蔽剧透" }, { "dota_disable_acknowledged_item_auto_equip", "不自动装备新物品" },
        { "dota_disable_external_application_hotkeys", "禁用外部程序热键" }, { "dota_plus_use_assistant", "Plus 助手" },
        { "sensitivity", "鼠标灵敏度" }, { "voice_vox", "语音自动开麦" }, { "chat_sound", "聊天提示音" }, { "closecaption", "字幕" },
        { "con_enable", "启用控制台" }, { "r_dota_render_occluded_npcs", "显示被遮挡的单位" }, { "input_button_code_is_scan_code_scd", "按键按位置识别" },
    };

    static string Convar(string n)
    {
        string name;
        if (ConvarNames.TryGetValue(n, out name)) return name;
        Match m;
        if ((m = Regex.Match(n, @"^chat_wheel_phrase_(\d+)$")).Success) return "聊天轮盘短语 " + m.Groups[1].Value;
        if ((m = Regex.Match(n, @"^chat_wheel_emoticon_(\d+)$")).Success) return "聊天轮盘表情 " + m.Groups[1].Value;
        if ((m = Regex.Match(n, @"^ping_wheel_(\d+)$")).Success) return "信号轮盘 " + m.Groups[1].Value;
        if ((m = Regex.Match(n, @"^dota_saved_camera_pos_(\d+)$")).Success) return "镜头存储位置 " + m.Groups[1].Value;
        if (n.StartsWith("dota_toasts_show_")) return "右下角提示 " + n.Substring(17);
        if (n.StartsWith("dota_minimap_")) return "小地图 " + n.Substring(13);
        if (n.StartsWith("dota_overlaymap_")) return "叠加小地图 " + n.Substring(16);
        if (n.StartsWith("dota_clip_builder_")) return "剪辑 " + n.Substring(18);
        if (n.StartsWith("joy_")) return "手柄 " + n.Substring(4);
        return n;
    }
}
