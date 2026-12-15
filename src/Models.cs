using System;
using System.Collections.Generic;
using System.Windows.Media;

namespace MinimalStickyNotes
{
    public class ChecklistItemData
    {
        public string Text { get; set; }
        public bool Done { get; set; }

        public ChecklistItemData()
        {
            Text = string.Empty;
            Done = false;
        }

        public ChecklistItemData(string text, bool done)
        {
            Text = text ?? string.Empty;
            Done = done;
        }
    }

    public class NoteSectionData
    {
        public string Id { get; set; }
        public string Title { get; set; }
        public double Weight { get; set; }
        public List<ChecklistItemData> Items { get; set; }

        public NoteSectionData()
        {
            Id = Guid.NewGuid().ToString("N").Substring(0, 8);
            Title = "待办";
            Weight = 1.0;
            Items = new List<ChecklistItemData>();
        }

        public NoteSectionData(string id, string title, double weight)
        {
            Id = string.IsNullOrEmpty(id) ? Guid.NewGuid().ToString("N").Substring(0, 8) : id;
            Title = title ?? "待办";
            Weight = weight > 0.2 ? weight : 1.0;
            Items = new List<ChecklistItemData>();
        }
    }

    public class NoteData
    {
        public string Id { get; set; }
        public List<NoteSectionData> Sections { get; set; }
        public string ThemeId { get; set; }
        public double Left { get; set; }
        public double Top { get; set; }
        public double Width { get; set; }
        public double Height { get; set; }
        public double Opacity { get; set; }
        public double FontSize { get; set; }
        public bool Topmost { get; set; }
        public bool Hidden { get; set; }
        public bool Collapsed { get; set; }
        public double TailTop { get; set; }
        public string UpdatedAt { get; set; }

        public NoteData()
        {
            Id = Guid.NewGuid().ToString("N").Substring(0, 12);
            Sections = CreateDefaultSections();
            ThemeId = "cream";
            Left = -1;
            Top = -1;
            Width = 312;
            Height = 640;
            Opacity = 0.96;
            FontSize = 13.5;
            Topmost = false;
            Hidden = false;
            Collapsed = false;
            TailTop = -1;
            UpdatedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
        }

        public static List<NoteSectionData> CreateDefaultSections()
        {
            List<NoteSectionData> list = new List<NoteSectionData>();
            list.Add(new NoteSectionData("long_term", "长期目标", 1.0));
            list.Add(new NoteSectionData("yesterday", "昨天收尾", 1.0));
            list.Add(new NoteSectionData("today", "今日目标", 1.0));
            return list;
        }

        public void EnsureSections()
        {
            if (Sections == null || Sections.Count == 0)
            {
                Sections = CreateDefaultSections();
            }
            for (int i = 0; i < Sections.Count; i++)
            {
                if (Sections[i].Items == null)
                {
                    Sections[i].Items = new List<ChecklistItemData>();
                }
                if (Sections[i].Weight < 0.25 || double.IsNaN(Sections[i].Weight))
                {
                    Sections[i].Weight = 1.0;
                }
            }
        }

        public bool IsEmpty()
        {
            if (Sections == null) return true;
            for (int i = 0; i < Sections.Count; i++)
            {
                List<ChecklistItemData> items = Sections[i].Items;
                if (items == null) continue;
                for (int j = 0; j < items.Count; j++)
                {
                    if (!string.IsNullOrWhiteSpace(items[j].Text)) return false;
                }
            }
            return true;
        }
    }

    public class NotesStoreFile
    {
        public int Version { get; set; }
        public List<NoteData> Notes { get; set; }

        public NotesStoreFile()
        {
            Version = 2;
            Notes = new List<NoteData>();
        }
    }

    public class NoteTheme
    {
        public string Id { get; private set; }
        public string DisplayName { get; private set; }
        public Color Background { get; private set; }
        public Color PaneBackground { get; private set; }
        public Color SurfaceTint { get; private set; }
        public Color Border { get; private set; }
        public Color PaneBorder { get; private set; }
        public Color Ink { get; private set; }
        public Color MutedInk { get; private set; }
        public Color Accent { get; private set; }
        public Color HoverFill { get; private set; }
        public Color SelectionFill { get; private set; }
        public Color Swatch { get; private set; }
        public Color ShadowColor { get; private set; }
        public double ShadowOpacity { get; private set; }
        public bool IsDark { get; private set; }

        public SolidColorBrush BackgroundBrush { get; private set; }
        public SolidColorBrush PaneBackgroundBrush { get; private set; }
        public SolidColorBrush SurfaceTintBrush { get; private set; }
        public SolidColorBrush BorderBrush { get; private set; }
        public SolidColorBrush PaneBorderBrush { get; private set; }
        public SolidColorBrush InkBrush { get; private set; }
        public SolidColorBrush MutedInkBrush { get; private set; }
        public SolidColorBrush AccentBrush { get; private set; }
        public SolidColorBrush HoverFillBrush { get; private set; }
        public SolidColorBrush SelectionFillBrush { get; private set; }
        public SolidColorBrush SwatchBrush { get; private set; }

        public NoteTheme(
            string id,
            string displayName,
            string bgHex,
            string paneBgHex,
            string tintHex,
            string borderHex,
            string paneBorderHex,
            string inkHex,
            string mutedHex,
            string accentHex,
            string hoverHex,
            string selectionHex,
            string swatchHex,
            string shadowHex,
            double shadowOpacity,
            bool isDark)
        {
            Id = id;
            DisplayName = displayName;
            Background = ParseColor(bgHex);
            PaneBackground = ParseColor(paneBgHex);
            SurfaceTint = ParseColor(tintHex);
            Border = ParseColor(borderHex);
            PaneBorder = ParseColor(paneBorderHex);
            Ink = ParseColor(inkHex);
            MutedInk = ParseColor(mutedHex);
            Accent = ParseColor(accentHex);
            HoverFill = ParseColor(hoverHex);
            SelectionFill = ParseColor(selectionHex);
            Swatch = ParseColor(swatchHex);
            ShadowColor = ParseColor(shadowHex);
            ShadowOpacity = shadowOpacity;
            IsDark = isDark;

            BackgroundBrush = Freeze(new SolidColorBrush(Background));
            PaneBackgroundBrush = Freeze(new SolidColorBrush(PaneBackground));
            SurfaceTintBrush = Freeze(new SolidColorBrush(SurfaceTint));
            BorderBrush = Freeze(new SolidColorBrush(Border));
            PaneBorderBrush = Freeze(new SolidColorBrush(PaneBorder));
            InkBrush = Freeze(new SolidColorBrush(Ink));
            MutedInkBrush = Freeze(new SolidColorBrush(MutedInk));
            AccentBrush = Freeze(new SolidColorBrush(Accent));
            HoverFillBrush = Freeze(new SolidColorBrush(HoverFill));
            SelectionFillBrush = Freeze(new SolidColorBrush(SelectionFill));
            SwatchBrush = Freeze(new SolidColorBrush(Swatch));
        }

        private static Color ParseColor(string hex)
        {
            return (Color)ColorConverter.ConvertFromString(hex);
        }

        private static SolidColorBrush Freeze(SolidColorBrush brush)
        {
            brush.Freeze();
            return brush;
        }
    }

    public static class ThemeCatalog
    {
        public static readonly NoteTheme[] All = new NoteTheme[]
        {
            new NoteTheme(
                "cream", "暖米纸",
                "#F7F3EA", "#FCF9F3", "#EFE9DC",
                "#E2D9C7", "#E8E0D0",
                "#2D2A26", "#8B8378", "#B88644",
                "#142D2A26", "#35C89B5E", "#F4EBDA",
                "#2A241C", 0.16, false),

            new NoteTheme(
                "butter", "淡鹅黄",
                "#F8F1D2", "#FDF9E5", "#EFE5BE",
                "#E3D8AA", "#EAE0B8",
                "#332E22", "#8B8164", "#B78F28",
                "#14332E22", "#35D1AE46", "#F7E7A9",
                "#2C2618", 0.15, false),

            new NoteTheme(
                "sage", "鼠尾草",
                "#E8F0E7", "#F3F8F2", "#DDE8DB",
                "#CDDCCC", "#D7E4D5",
                "#253027", "#728476", "#588362",
                "#14253027", "#356E9E77", "#CFE2CD",
                "#1D2920", 0.15, false),

            new NoteTheme(
                "mist", "雾海蓝",
                "#E8F0F6", "#F3F8FC", "#DCE7F0",
                "#CBD9E6", "#D6E2EC",
                "#232E3A", "#6E8192", "#517BA0",
                "#14232E3A", "#356895BC", "#CEE0EE",
                "#1B2530", 0.15, false),

            new NoteTheme(
                "rose", "烟熏粉",
                "#F5EBEB", "#FBF5F5", "#ECDDDD",
                "#E2CECE", "#E9D8D8",
                "#36282A", "#90767A", "#B26B74",
                "#1436282A", "#35C4848B", "#EED4D6",
                "#2E2022", 0.15, false),

            new NoteTheme(
                "charcoal", "曜石炭",
                "#222221", "#2A2A28", "#31312F",
                "#3A3936", "#363532",
                "#ECEAE4", "#928E86", "#D4A866",
                "#1CECEAE4", "#45D4A866", "#333331",
                "#000000", 0.34, true)
        };

        public static NoteTheme Get(string id)
        {
            if (!string.IsNullOrEmpty(id))
            {
                for (int i = 0; i < All.Length; i++)
                {
                    if (string.Equals(All[i].Id, id, StringComparison.OrdinalIgnoreCase))
                    {
                        return All[i];
                    }
                }
            }
            return All[0];
        }
    }
}
