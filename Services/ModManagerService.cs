using System.IO;
using SampLauncher.Models;

namespace SampLauncher.Services;

public sealed class ModManagerService
{
    private static readonly Dictionary<string, (string Desc, bool Core)> KnownDescriptions = new(StringComparer.OrdinalIgnoreCase)
    {
        ["UltraFPS_SA.asi"] = ("Главный Rust-движок FPS: снятие лимита 94 FPS samp.dll, многопоток CCX, кэш D3D9 сэмплеров, 3D-тексты и анти-фриз мыши.", true),
        ["SilentPatchSA.asi"] = ("Классические багфиксы GTA SA и нормальная частота обновления монитора.", true),
        ["crashes.asi"] = ("Антикрашер, фикс чёрных дорог, отключение тяжёлых бликов и лишних вспышек.", true),
        ["fog_editor.asi"] = ("Тонкая настройка дальности тумана и дистанции прорисовки в реальном времени.", false),
        ["GTASA.WidescreenFix.asi"] = ("Корректные пропорции HUD/радара 16:9, настройка SMAA и масштаба интерфейса.", false),
        ["flickr.asi"] = ("Убирает мерцание текстур и далёкого маппинга на высокой скорости.", false),
        ["resetRemove.asi"] = ("Сброс застрявших удалённых объектов карты при реконнекте на сервер.", false),
        ["menupatch.asi"] = ("Мгновенное открытие/закрытие меню паузы ESC без задержек.", false),
        ["InfiniteSprintByDarkP1xel.asi"] = ("Бесконечный бег персонажа без траты выносливости.", false),
        ["InterfaceEditor.asi"] = ("Редактор позиций и цветов стандартного HUD по InterfaceEditor.ini.", false),
        ["CLEO.asi"] = ("Ядро CLEO 4 для запуска .cs скриптов.", true),
        ["SAMPFUNCS.asi"] = ("Платформа SAMPFUNCS для .sf плагинов и консоли SA-MP.", false),
        ["MoonLoader.asi"] = ("Среда Lua 5.1 для .lua скриптов (fps_meter, ugenrl и др.).", false),
        ["modloader.asi"] = ("Подгрузка текстурных/модельных паков из папки modloader.", false),

        ["fps_meter.lua"] = ("Команда /fps в чате SA-MP для включения/выключения HUD-счётчика UltraFPS.", false),
        ["ugenrl.lua"] = ("Ultimate GENRL — кастомные и лёгкие звуки выстрелов/попаданий (без стандартного банка).", false),
        ["recolorer.lua"] = ("Перекраска полосок ХП/брони/денег HUD.", false),
        ["imgui_notf.lua"] = ("Библиотека ImGui-уведомлений для Lua-скриптов.", false),
        ["SF Integration.lua"] = ("Интеграция MoonLoader и SAMPFUNCS.", false),

        ["automapzoom.sf"] = ("Плавный зум мини-карты по клавише.", false),
        ["GameExitFixbyRomelo.sf"] = ("Быстрое завершение gta_sa.exe без зависания при /q.", true),
        ["GTAMemory_fix.sf"] = ("Дополнительный фикс распределения памяти SAMPFUNCS.", false),
        ["Player_Remover.sf"] = ("Удаление лишних игроков/транспорта в зоне стрима (может конфликтовать с антивирусом).", false),
        ["EasyCMD.cs"] = ("Быстрые чат-команды CLEO.", false),

        ["dump_pro.asi"] = ("Отладочный зонд дампов (диагностика — рекомендуется ВЫКЛ для игры).", false),
        ["fps_probe.asi"] = ("Отладочный FPS-зонд (диагностика — рекомендуется ВЫКЛ для игры).", false),
        ["mt_d3d_probe.asi"] = ("Отладочный D3D9-логгер gta_sa_d3d9.log (лучше ВЫКЛ чтобы не писать лог на диск).", false),
        ["phase_probe.asi"] = ("Отладочный зонд фаз кадра (диагностика — рекомендуется ВЫКЛ для игры).", false),
    };

    public List<ModEntryInfo> ScanMods(string gameDir)
    {
        var list = new List<ModEntryInfo>();
        if (string.IsNullOrWhiteSpace(gameDir) || !Directory.Exists(gameDir))
            return list;

        void ScanFolder(string dir, string ext, string category)
        {
            if (!Directory.Exists(dir)) return;
            foreach (string file in Directory.GetFiles(dir))
            {
                string fn = Path.GetFileName(file);
                bool enabled = fn.EndsWith(ext, StringComparison.OrdinalIgnoreCase);
                bool disabled = fn.EndsWith(ext + ".off", StringComparison.OrdinalIgnoreCase);
                if (!enabled && !disabled) continue;

                string baseName = enabled ? fn : fn[..^4];
                string activePath = Path.Combine(dir, baseName);
                string offPath = activePath + ".off";

                bool isProbe = baseName.Contains("probe", StringComparison.OrdinalIgnoreCase)
                            || baseName.Equals("dump_pro.asi", StringComparison.OrdinalIgnoreCase);

                KnownDescriptions.TryGetValue(baseName, out var meta);
                string cat = isProbe ? "Отладка и логирование" : category;
                string desc = !string.IsNullOrEmpty(meta.Desc)
                    ? meta.Desc
                    : $"Модуль {baseName} ({category}).";

                list.Add(new ModEntryInfo
                {
                    Name = baseName,
                    Category = cat,
                    Description = desc,
                    ActivePath = activePath,
                    OffPath = offPath,
                    IsEnabled = enabled,
                    IsCore = meta.Core,
                    SizeKB = Math.Round(new FileInfo(file).Length / 1024.0, 1)
                });
            }
        }

        ScanFolder(gameDir, ".asi", "Движок и ASI-плагины");
        ScanFolder(Path.Combine(gameDir, "cleo"), ".cs", "Скрипты CLEO");
        ScanFolder(Path.Combine(gameDir, "moonloader"), ".lua", "Скрипты MoonLoader");
        ScanFolder(Path.Combine(gameDir, "SAMPFUNCS"), ".sf", "Плагины SAMPFUNCS");

        return list
            .OrderByDescending(m => m.IsCore)
            .ThenBy(m => m.Category)
            .ThenBy(m => m.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public (bool ok, string msg) SetModEnabled(ModEntryInfo mod, bool enable)
    {
        try
        {
            if (enable)
            {
                if (File.Exists(mod.ActivePath)) { mod.IsEnabled = true; return (true, $"{mod.Name} уже включён"); }
                if (!File.Exists(mod.OffPath)) return (false, $"Файл не найден: {mod.OffPath}");
                File.Move(mod.OffPath, mod.ActivePath);
                mod.IsEnabled = true;
                return (true, $"Включён мод {mod.Name}");
            }
            else
            {
                if (File.Exists(mod.OffPath)) { mod.IsEnabled = false; return (true, $"{mod.Name} уже выключен"); }
                if (!File.Exists(mod.ActivePath)) return (false, $"Файл не найден: {mod.ActivePath}");
                File.Move(mod.ActivePath, mod.OffPath);
                mod.IsEnabled = false;
                return (true, $"Отключён мод {mod.Name}");
            }
        }
        catch (Exception ex)
        {
            return (false, $"Не удалось переключить {mod.Name} (закройте игру): {ex.Message}");
        }
    }
}

