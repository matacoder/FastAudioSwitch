using System;
using System.Collections.Generic;
using System.Globalization;

namespace FastAudioSwitch
{
    // Two languages, one lookup table, no satellite assemblies: the whole app
    // has to stay a single portable .exe.
    internal static class Loc
    {
        public const string English = "en";
        public const string Russian = "ru";

        private static string _language = DetectSystemLanguage();

        public static string Language
        {
            get { return _language; }
            set { _language = (value == Russian) ? Russian : English; }
        }

        public static string DetectSystemLanguage()
        {
            try
            {
                return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ru" ? Russian : English;
            }
            catch (Exception)
            {
                return English;
            }
        }

        public static string T(string key)
        {
            string[] pair;
            if (!Strings.TryGetValue(key, out pair))
                return key;
            return _language == Russian ? pair[1] : pair[0];
        }

        public static string T(string key, params object[] args)
        {
            return string.Format(T(key), args);
        }

        // { key, { english, russian } }
        private static readonly Dictionary<string, string[]> Strings =
            new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            { "app.name", new[] { "Fast Audio Switch", "Fast Audio Switch" } },

            { "menu.settings", new[] { "Settings…", "Настройки…" } },
            { "menu.exit", new[] { "Exit", "Выход" } },
            { "menu.empty", new[] { "No outputs chosen — open Settings", "Выходы не выбраны — откройте настройки" } },
            { "menu.unavailable", new[] { "not connected", "не подключено" } },

            { "tray.active", new[] { "Active: {0}", "Активно: {0}" } },
            { "tray.unknown", new[] { "Active output is not in your list", "Активный выход не из вашего списка" } },

            { "s.title", new[] { "Fast Audio Switch — Settings", "Fast Audio Switch — Настройки" } },
            { "s.intro", new[] {
                "Tick the outputs you want in the tray menu and give them short names. A left click on the tray icon switches between them.",
                "Отметьте выходы, которые нужны в меню трея, и задайте им короткие названия. Левый клик по значку переключает между ними." } },
            { "s.colShow", new[] { "Show", "Показывать" } },
            { "s.colSystem", new[] { "System device", "Системное устройство" } },
            { "s.colName", new[] { "Your name", "Ваше название" } },
            { "s.colBadge", new[] { "Icon", "Значок" } },
            { "s.colColor", new[] { "Color", "Цвет" } },
            { "s.showAll", new[] { "Show disconnected devices too", "Показывать также отключённые устройства" } },
            { "s.refresh", new[] { "Refresh", "Обновить" } },
            { "s.hintMissing", new[] {
                "No HDMI or TV output in the list? Switch that screen on — Windows only shows it while it is connected.",
                "Нет в списке HDMI или телевизора? Включите этот экран — Windows показывает такой выход, только пока он подключён." } },
            { "s.optComms", new[] { "Also switch the communications device", "Переключать также устройство связи" } },
            { "s.optToast", new[] { "Show a popup when switching", "Показывать подсказку при переключении" } },
            { "s.optHotkey", new[] { "Global hotkey", "Глобальная горячая клавиша" } },
            { "s.optAutostart", new[] { "Start with Windows", "Запускать вместе с Windows" } },
            { "s.optTrayAlways", new[] {
                "Always show the icon next to the clock",
                "Всегда показывать значок рядом с часами" } },
            { "s.optStartMenu", new[] { "Add to the Start menu", "Добавить в меню «Пуск»" } },
            { "s.openFolder", new[] { "Program folder", "Папка программы" } },
            { "s.settingsAt", new[] { "Settings: {0}", "Настройки: {0}" } },
            { "s.language", new[] { "Language", "Язык" } },
            { "s.save", new[] { "Save", "Сохранить" } },
            { "s.cancel", new[] { "Cancel", "Отмена" } },

            { "s.stateUnplugged", new[] { "not connected", "не подключено" } },
            { "s.stateAbsent", new[] { "not present", "отсутствует" } },
            { "s.stateDisabled", new[] { "disabled in Windows", "отключено в Windows" } },
            { "s.stateSaved", new[] { "saved, not found now", "сохранено, сейчас не найдено" } },

            { "s.hotkeyHint", new[] { "Click and press a key combination", "Щёлкните и нажмите сочетание клавиш" } },
            { "s.hotkeyNone", new[] { "not set", "не задано" } },
            { "s.hotkeyBusy", new[] {
                "Windows would not give us {0} — another app already uses it. Pick a different combination.",
                "Windows не отдал сочетание {0} — его уже занимает другая программа. Выберите другое." } },

            { "i.failed", new[] { "Could not finish: {0}", "Не удалось завершить: {0}" } },

            { "e.title", new[] { "Fast Audio Switch", "Fast Audio Switch" } },
            { "e.switchFailed", new[] { "Could not switch to “{0}”.", "Не удалось переключиться на «{0}»." } },
            { "e.deviceGone", new[] { "“{0}” is not connected right now.", "«{0}» сейчас не подключено." } },
            { "e.pickTwo", new[] {
                "Tick at least one output so there is something to switch to.",
                "Отметьте хотя бы один выход, иначе переключать будет нечего." } }
        };
    }
}
