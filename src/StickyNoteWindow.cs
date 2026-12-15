using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using WinForms = System.Windows.Forms;

namespace MinimalStickyNotes
{
    public class StickyNoteWindow : Window
    {
        private const double ShadowMargin = 14.0;
        private const double SideEarWidth = 24.0;
        private const double SideEarHeight = 92.0;
        private const double LeftOuterMargin = ShadowMargin + SideEarWidth;
        private const double MinCardWidth = 236.0;
        private const double MinCardHeight = 300.0;
        private const double MinSectionHeight = 76.0;

        private const double TailWidth = 34.0;
        private const double TailHeight = 104.0;
        private const double TailLeftShadowPad = 14.0;
        private const double TailVertShadowPad = 14.0;

        [StructLayout(LayoutKind.Sequential)]
        private struct NativePoint
        {
            public int X;
            public int Y;
        }

        [DllImport("user32.dll")]
        private static extern bool GetCursorPos(out NativePoint lpPoint);

        private static readonly FontFamily PaperFont = new FontFamily("Segoe UI Variable Text, Microsoft YaHei UI, Segoe UI");
        private static readonly Style ThinScrollViewerStyle = BuildThinScrollViewerStyle();
        private static readonly Style MinimalSliderStyle = BuildMinimalSliderStyle();
        private static readonly Style MinimalSplitterStyle = BuildMinimalSplitterStyle();

        public NoteData Data { get; private set; }

        public event Action<StickyNoteWindow> Changed;
        public event Action<StickyNoteWindow> NewNoteRequested;
        public event Action<StickyNoteWindow> DeleteRequested;
        public event Action<StickyNoteWindow> HideRequested;

        private NoteTheme _theme;
        private bool _isInitializing;
        private bool _isTransitioningCollapse;
        private bool _isAppearanceOpen;
        private bool _isConfirmOpen;

        private Grid _rootGrid;
        private Border _cardBorder;
        private DropShadowEffect _shadowEffect;
        private Border _topAccentLine;
        private Grid _headerGrid;
        private Grid _headerChrome;
        private Border _dragPill;
        private Ellipse _pinnedIdleDot;

        private Button _btnNew;
        private Button _btnPin;
        private Button _btnAppearance;
        private Button _btnClose;

        // Left-side middle collapse ear (›)
        private Border _sideCollapseEar;
        private DropShadowEffect _sideEarShadow;
        private Path _sideEarChevron;

        private Border _appearanceDrawer;
        private WrapPanel _swatchPanel;
        private Slider _opacitySlider;
        private TextBlock _opacityValueText;
        private TextBlock _fontSizeValueText;
        private Button _btnFontDown;
        private Button _btnFontUp;

        private Border _confirmBar;
        private TextBlock _confirmPromptText;
        private Button _btnConfirmHide;
        private Button _btnConfirmDelete;
        private Button _btnConfirmCancel;

        private Grid _sectionsGrid;
        private readonly List<RowDefinition> _sectionRows = new List<RowDefinition>();
        private readonly List<StackPanel> _sectionItemPanels = new List<StackPanel>();
        private readonly List<TextBlock> _sectionCountLabels = new List<TextBlock>();
        private readonly List<Border> _sectionPaneBorders = new List<Border>();
        private readonly List<Border> _sectionDividers = new List<Border>();
        private readonly List<Border> _sectionAccentPills = new List<Border>();
        private readonly List<TextBox> _sectionTitleBoxes = new List<TextBox>();
        private readonly List<Button> _sectionQuickAddButtons = new List<Button>();
        private readonly List<Button> _sectionAddGhostButtons = new List<Button>();
        private readonly List<Thumb> _resizeThumbs = new List<Thumb>();

        private Grid _footerGrid;
        private TextBlock _statusText;
        private Path _resizeGripPath;

        // Right-edge collapsed tail UI
        private Border _tailBorder;
        private DropShadowEffect _tailShadow;
        private Path _tailChevron;
        private TextBlock _tailCountText;
        private Border _tailAccentBar;
        private bool _tailMouseDown;
        private bool _tailDragged;
        private double _tailDragStartScreenY;
        private double _tailDragStartWindowTop;

        public StickyNoteWindow(NoteData data)
        {
            Data = data;
            Data.EnsureSections();
            _theme = ThemeCatalog.Get(data.ThemeId);
            _isInitializing = true;

            ConfigureWindow();
            BuildVisualTree();
            ApplyTheme();
            SyncFromData();

            _isInitializing = false;
            UpdateHeaderVisualState(false, true);

            Loaded += delegate
            {
                if (Data.Collapsed)
                {
                    ApplyCollapsedPresentation(false);
                }
            };
        }

        private void ConfigureWindow()
        {
            Title = "极简待办便签";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            FontFamily = PaperFont;

            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            TextOptions.SetTextRenderingMode(this, TextRenderingMode.ClearType);

            NoteStorage.EnsureOnScreen(Data);
            Left = Data.Left;
            Top = Data.Top;
            Width = Math.Max(MinCardWidth, Data.Width) + LeftOuterMargin + ShadowMargin;
            Height = Math.Max(MinCardHeight, Data.Height) + ShadowMargin * 2;
            Topmost = Data.Topmost;

            MouseEnter += OnWindowMouseEnter;
            MouseLeave += OnWindowMouseLeave;
            PreviewKeyDown += OnWindowPreviewKeyDown;
            PreviewMouseWheel += OnWindowPreviewMouseWheel;
            LocationChanged += OnWindowLocationOrSizeChanged;
            SizeChanged += OnWindowLocationOrSizeChanged;
            Activated += delegate { UpdateElevation(true); };
            Deactivated += delegate
            {
                UpdateElevation(false);
                if (_isAppearanceOpen) ToggleAppearanceDrawer(false);
                if (_isConfirmOpen) ToggleConfirmBar(false);
            };
        }

        private void BuildVisualTree()
        {
            _rootGrid = new Grid();
            _rootGrid.Background = Brushes.Transparent;

            // --- 1. Expanded Card ---
            _shadowEffect = new DropShadowEffect();
            _shadowEffect.BlurRadius = 22;
            _shadowEffect.ShadowDepth = 6;
            _shadowEffect.Direction = 270;
            _shadowEffect.RenderingBias = RenderingBias.Quality;

            _cardBorder = new Border();
            _cardBorder.Margin = new Thickness(LeftOuterMargin, ShadowMargin, ShadowMargin, ShadowMargin);
            _cardBorder.CornerRadius = new CornerRadius(14);
            _cardBorder.BorderThickness = new Thickness(1);
            _cardBorder.SnapsToDevicePixels = true;
            _cardBorder.Effect = _shadowEffect;

            Grid cardLayout = new Grid();
            cardLayout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(36) });                   // 0: Header
            cardLayout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });                      // 1: Appearance drawer
            cardLayout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });                      // 2: Confirm bar
            cardLayout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // 3: 3-Section Split Body
            cardLayout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(20) });                   // 4: Footer

            _topAccentLine = new Border();
            _topAccentLine.Height = 1.0;
            _topAccentLine.Margin = new Thickness(16, 0, 16, 0);
            _topAccentLine.VerticalAlignment = VerticalAlignment.Top;
            _topAccentLine.Opacity = 0.55;
            _topAccentLine.IsHitTestVisible = false;
            Grid.SetRow(_topAccentLine, 0);
            cardLayout.Children.Add(_topAccentLine);

            // Header drag zone
            _headerGrid = new Grid();
            _headerGrid.Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0));
            _headerGrid.MouseLeftButtonDown += OnHeaderMouseLeftButtonDown;
            Grid.SetRow(_headerGrid, 0);

            _pinnedIdleDot = new Ellipse();
            _pinnedIdleDot.Width = 6;
            _pinnedIdleDot.Height = 6;
            _pinnedIdleDot.HorizontalAlignment = HorizontalAlignment.Right;
            _pinnedIdleDot.VerticalAlignment = VerticalAlignment.Center;
            _pinnedIdleDot.Margin = new Thickness(0, 0, 14, 0);
            _pinnedIdleDot.IsHitTestVisible = false;
            _pinnedIdleDot.Opacity = 0;
            _headerGrid.Children.Add(_pinnedIdleDot);

            _headerChrome = new Grid();
            _headerChrome.Margin = new Thickness(8, 0, 8, 0);
            _headerChrome.Opacity = 0;

            _btnNew = CreateIconButton("M 7,2.5 L 7,11.5 M 2.5,7 L 11.5,7", "新建分格便签 (Ctrl+N)");
            _btnNew.HorizontalAlignment = HorizontalAlignment.Left;
            _btnNew.Click += delegate
            {
                if (NewNoteRequested != null) NewNoteRequested(this);
            };
            _headerChrome.Children.Add(_btnNew);

            _dragPill = new Border();
            _dragPill.Width = 30;
            _dragPill.Height = 3.5;
            _dragPill.CornerRadius = new CornerRadius(2);
            _dragPill.HorizontalAlignment = HorizontalAlignment.Center;
            _dragPill.VerticalAlignment = VerticalAlignment.Center;
            _dragPill.Opacity = 0.28;
            _dragPill.IsHitTestVisible = false;
            _headerChrome.Children.Add(_dragPill);

            StackPanel rightTools = new StackPanel();
            rightTools.Orientation = Orientation.Horizontal;
            rightTools.HorizontalAlignment = HorizontalAlignment.Right;
            rightTools.VerticalAlignment = VerticalAlignment.Center;

            // Pin button
            _btnPin = CreateIconButton("M 5,2.5 L 9,2.5 L 8.5,6.5 L 10.5,8.5 L 3.5,8.5 L 5.5,6.5 Z M 7,8.5 L 7,12.2", "置顶显示 (Ctrl+T)");
            _btnPin.Click += delegate { ToggleTopmost(); };

            // Palette / Appearance button
            _btnAppearance = CreateIconButton("M 7,2.2 A 4.8,4.8 0 1 1 6.99,2.2 Z M 7,5.2 A 1.8,1.8 0 1 1 6.99,5.2 Z", "配色与透明度");
            _btnAppearance.Click += delegate { ToggleAppearanceDrawer(!_isAppearanceOpen); };

            // Close / Delete button
            _btnClose = CreateIconButton("M 3.8,3.8 L 10.2,10.2 M 10.2,3.8 L 3.8,10.2", "隐藏或删除便签");
            _btnClose.Click += delegate { OnCloseButtonClicked(); };

            rightTools.Children.Add(_btnPin);
            rightTools.Children.Add(_btnAppearance);
            rightTools.Children.Add(_btnClose);
            _headerChrome.Children.Add(rightTools);

            _headerGrid.Children.Add(_headerChrome);
            cardLayout.Children.Add(_headerGrid);

            // Appearance drawer (Row 1)
            _appearanceDrawer = BuildAppearanceDrawer();
            Grid.SetRow(_appearanceDrawer, 1);
            cardLayout.Children.Add(_appearanceDrawer);

            // Confirm bar (Row 2)
            _confirmBar = BuildConfirmBar();
            Grid.SetRow(_confirmBar, 2);
            cardLayout.Children.Add(_confirmBar);

            // Partitioned Adaptive Sections Body (Row 3)
            _sectionsGrid = new Grid();
            _sectionsGrid.Margin = new Thickness(10, 2, 10, 2);
            Grid.SetRow(_sectionsGrid, 3);
            BuildSectionsLayout();
            cardLayout.Children.Add(_sectionsGrid);

            // Footer micro-bar (Row 4)
            _footerGrid = new Grid();
            _footerGrid.Margin = new Thickness(14, 0, 10, 4);
            _footerGrid.Opacity = 0;
            _footerGrid.IsHitTestVisible = false;
            Grid.SetRow(_footerGrid, 4);

            _statusText = new TextBlock();
            _statusText.FontSize = 10.5;
            _statusText.VerticalAlignment = VerticalAlignment.Center;
            _statusText.Opacity = 0.72;
            _footerGrid.Children.Add(_statusText);

            _resizeGripPath = new Path();
            _resizeGripPath.Data = Geometry.Parse("M 9,1 L 1,9 M 9,5 L 5,9");
            _resizeGripPath.StrokeThickness = 1.2;
            _resizeGripPath.StrokeStartLineCap = PenLineCap.Round;
            _resizeGripPath.StrokeEndLineCap = PenLineCap.Round;
            _resizeGripPath.HorizontalAlignment = HorizontalAlignment.Right;
            _resizeGripPath.VerticalAlignment = VerticalAlignment.Bottom;
            _resizeGripPath.Margin = new Thickness(0, 0, 1, 2);
            _resizeGripPath.Opacity = 0.45;
            _footerGrid.Children.Add(_resizeGripPath);

            cardLayout.Children.Add(_footerGrid);

            _cardBorder.Child = cardLayout;
            _rootGrid.Children.Add(_cardBorder);

            AddResizeThumbs(_rootGrid);

            // --- 1b. Left-Side Middle Collapse Ear (placed above left resize thumb) ---
            _sideCollapseEar = BuildSideCollapseEar();
            _rootGrid.Children.Add(_sideCollapseEar);

            // --- 2. Right-Edge Collapsed Tail ---
            _tailBorder = BuildCollapsedTail();
            _tailBorder.Visibility = Visibility.Collapsed;
            _rootGrid.Children.Add(_tailBorder);

            Content = _rootGrid;
        }

        private Border BuildSideCollapseEar()
        {
            _sideEarShadow = new DropShadowEffect();
            _sideEarShadow.BlurRadius = 12;
            _sideEarShadow.ShadowDepth = 2;
            _sideEarShadow.Direction = 180;
            _sideEarShadow.RenderingBias = RenderingBias.Quality;

            Border ear = new Border();
            ear.Width = SideEarWidth + 1;
            ear.Height = SideEarHeight;
            ear.HorizontalAlignment = HorizontalAlignment.Left;
            ear.VerticalAlignment = VerticalAlignment.Center;
            ear.Margin = new Thickness(ShadowMargin, 0, 0, 0);
            ear.CornerRadius = new CornerRadius(10, 0, 0, 10);
            ear.BorderThickness = new Thickness(1, 1, 0, 1);
            ear.Cursor = Cursors.Hand;
            ear.SnapsToDevicePixels = true;
            ear.Effect = _sideEarShadow;
            ear.ToolTip = "点击收起至屏幕右侧 (Ctrl+H)";

            Grid inner = new Grid();
            inner.IsHitTestVisible = false;
            inner.HorizontalAlignment = HorizontalAlignment.Stretch;
            inner.VerticalAlignment = VerticalAlignment.Stretch;

            // Crisp right-pointing chevron ›
            _sideEarChevron = new Path();
            _sideEarChevron.Data = Geometry.Parse("M 2.2,1.5 L 7.5,6.8 L 2.2,12.1");
            _sideEarChevron.Width = 9;
            _sideEarChevron.Height = 13;
            _sideEarChevron.Stretch = Stretch.Uniform;
            _sideEarChevron.StrokeThickness = 1.95;
            _sideEarChevron.StrokeStartLineCap = PenLineCap.Round;
            _sideEarChevron.StrokeEndLineCap = PenLineCap.Round;
            _sideEarChevron.StrokeLineJoin = PenLineJoin.Round;
            _sideEarChevron.HorizontalAlignment = HorizontalAlignment.Center;
            _sideEarChevron.VerticalAlignment = VerticalAlignment.Center;
            inner.Children.Add(_sideEarChevron);

            ear.Child = inner;

            ear.MouseEnter += delegate
            {
                _sideCollapseEar.Background = _theme.SurfaceTintBrush;
                _sideEarChevron.Stroke = _theme.AccentBrush;
            };
            ear.MouseLeave += delegate
            {
                _sideCollapseEar.Background = _theme.BackgroundBrush;
                _sideEarChevron.Stroke = _theme.MutedInkBrush;
            };
            ear.MouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e)
            {
                e.Handled = true;
                CollapseToRightEdge();
            };

            return ear;
        }

        private Border BuildCollapsedTail()
        {
            _tailShadow = new DropShadowEffect();
            _tailShadow.BlurRadius = 14;
            _tailShadow.ShadowDepth = 2;
            _tailShadow.Direction = 180;
            _tailShadow.RenderingBias = RenderingBias.Quality;

            Border tail = new Border();
            tail.Width = TailWidth;
            tail.Height = TailHeight;
            tail.HorizontalAlignment = HorizontalAlignment.Right;
            tail.VerticalAlignment = VerticalAlignment.Center;
            tail.Margin = new Thickness(TailLeftShadowPad, TailVertShadowPad, 0, TailVertShadowPad);
            tail.CornerRadius = new CornerRadius(12, 0, 0, 12);
            tail.BorderThickness = new Thickness(1, 1, 0, 1);
            tail.Cursor = Cursors.Hand;
            tail.SnapsToDevicePixels = true;
            tail.Effect = _tailShadow;
            tail.ToolTip = "点击任意位置展开便签（按住可上下拖动停靠高度）";

            Grid inner = new Grid();
            inner.IsHitTestVisible = false;
            inner.HorizontalAlignment = HorizontalAlignment.Stretch;
            inner.VerticalAlignment = VerticalAlignment.Stretch;

            // Slim right-edge accent strip (flush right, never overlaps chevron/count)
            _tailAccentBar = new Border();
            _tailAccentBar.Width = 3;
            _tailAccentBar.Height = 32;
            _tailAccentBar.CornerRadius = new CornerRadius(1.5, 0, 0, 1.5);
            _tailAccentBar.HorizontalAlignment = HorizontalAlignment.Right;
            _tailAccentBar.VerticalAlignment = VerticalAlignment.Center;
            _tailAccentBar.Opacity = 0.65;
            inner.Children.Add(_tailAccentBar);

            StackPanel contentStack = new StackPanel();
            contentStack.HorizontalAlignment = HorizontalAlignment.Center;
            contentStack.VerticalAlignment = VerticalAlignment.Center;
            contentStack.Margin = new Thickness(0, 0, 3, 0);

            // Larger, crisp left-pointing chevron ‹
            _tailChevron = new Path();
            _tailChevron.Data = Geometry.Parse("M 7.5,1.5 L 2.2,6.8 L 7.5,12.1");
            _tailChevron.Width = 10;
            _tailChevron.Height = 14;
            _tailChevron.Stretch = Stretch.Uniform;
            _tailChevron.StrokeThickness = 2.0;
            _tailChevron.StrokeStartLineCap = PenLineCap.Round;
            _tailChevron.StrokeEndLineCap = PenLineCap.Round;
            _tailChevron.StrokeLineJoin = PenLineJoin.Round;
            _tailChevron.HorizontalAlignment = HorizontalAlignment.Center;
            contentStack.Children.Add(_tailChevron);

            // Pending todo count badge
            _tailCountText = new TextBlock();
            _tailCountText.FontSize = 11.5;
            _tailCountText.FontWeight = FontWeights.SemiBold;
            _tailCountText.HorizontalAlignment = HorizontalAlignment.Center;
            _tailCountText.Margin = new Thickness(0, 7, 0, 0);
            contentStack.Children.Add(_tailCountText);

            inner.Children.Add(contentStack);
            tail.Child = inner;

            tail.MouseEnter += delegate
            {
                _tailAccentBar.Opacity = 1.0;
                _tailBorder.Opacity = 1.0;
                _tailBorder.Background = _theme.SurfaceTintBrush;
            };
            tail.MouseLeave += delegate
            {
                _tailAccentBar.Opacity = 0.65;
                _tailBorder.Opacity = Math.Max(0.88, Data.Opacity);
                _tailBorder.Background = _theme.PaneBackgroundBrush;
            };
            tail.MouseLeftButtonDown += OnTailMouseLeftButtonDown;
            tail.MouseMove += OnTailMouseMove;
            tail.MouseLeftButtonUp += OnTailMouseLeftButtonUp;
            tail.LostMouseCapture += delegate
            {
                if (Mouse.LeftButton != MouseButtonState.Pressed)
                {
                    _tailMouseDown = false;
                    _tailDragged = false;
                }
            };

            return tail;
        }

        private void BuildSectionsLayout()
        {
            _sectionsGrid.Children.Clear();
            _sectionsGrid.RowDefinitions.Clear();
            _sectionRows.Clear();
            _sectionItemPanels.Clear();
            _sectionCountLabels.Clear();
            _sectionPaneBorders.Clear();
            _sectionDividers.Clear();
            _sectionAccentPills.Clear();
            _sectionTitleBoxes.Clear();
            _sectionQuickAddButtons.Clear();
            _sectionAddGhostButtons.Clear();

            Data.EnsureSections();
            int count = Data.Sections.Count;

            for (int i = 0; i < count; i++)
            {
                NoteSectionData sec = Data.Sections[i];
                int gridRow = i * 2;

                RowDefinition rowDef = new RowDefinition();
                rowDef.Height = new GridLength(sec.Weight > 0.2 ? sec.Weight : 1.0, GridUnitType.Star);
                rowDef.MinHeight = MinSectionHeight;
                _sectionsGrid.RowDefinitions.Add(rowDef);
                _sectionRows.Add(rowDef);

                Border pane = BuildSectionPane(i, sec);
                Grid.SetRow(pane, gridRow);
                _sectionsGrid.Children.Add(pane);

                if (i < count - 1)
                {
                    RowDefinition splitRow = new RowDefinition();
                    splitRow.Height = new GridLength(8);
                    _sectionsGrid.RowDefinitions.Add(splitRow);

                    GridSplitter splitter = new GridSplitter();
                    splitter.Height = 8;
                    splitter.HorizontalAlignment = HorizontalAlignment.Stretch;
                    splitter.VerticalAlignment = VerticalAlignment.Center;
                    splitter.ResizeDirection = GridResizeDirection.Rows;
                    splitter.ResizeBehavior = GridResizeBehavior.PreviousAndNext;
                    splitter.Cursor = Cursors.SizeNS;
                    splitter.ShowsPreview = false;
                    splitter.Style = MinimalSplitterStyle;
                    splitter.ToolTip = "上下拖动调整分格比例（双击均分）";
                    splitter.DragCompleted += OnSplitterDragCompleted;
                    splitter.MouseDoubleClick += delegate { ResetSectionWeights(); };
                    Grid.SetRow(splitter, gridRow + 1);
                    _sectionsGrid.Children.Add(splitter);
                }
            }
        }

        private Border BuildSectionPane(int sectionIndex, NoteSectionData sec)
        {
            Border pane = new Border();
            pane.CornerRadius = new CornerRadius(10);
            pane.BorderThickness = new Thickness(1);
            pane.SnapsToDevicePixels = true;
            _sectionPaneBorders.Add(pane);

            Grid layout = new Grid();
            layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(28) });
            layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1) });
            layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            // Section Header
            Grid header = new Grid();
            header.Margin = new Thickness(10, 4, 6, 2);
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetRow(header, 0);

            Border accentPill = new Border();
            accentPill.Width = 3;
            accentPill.Height = 11;
            accentPill.CornerRadius = new CornerRadius(1.5);
            accentPill.VerticalAlignment = VerticalAlignment.Center;
            accentPill.Margin = new Thickness(0, 0, 7, 0);
            Grid.SetColumn(accentPill, 0);
            header.Children.Add(accentPill);
            _sectionAccentPills.Add(accentPill);

            TextBox titleBox = new TextBox();
            titleBox.Text = sec.Title ?? "待办";
            titleBox.FontWeight = FontWeights.SemiBold;
            titleBox.BorderThickness = new Thickness(0);
            titleBox.Background = Brushes.Transparent;
            titleBox.VerticalAlignment = VerticalAlignment.Center;
            titleBox.Padding = new Thickness(0);
            titleBox.FocusVisualStyle = null;
            titleBox.ToolTip = "点击可修改分格名称";
            titleBox.TextChanged += delegate
            {
                if (_isInitializing) return;
                sec.Title = titleBox.Text;
                NotifyChanged();
            };
            Grid.SetColumn(titleBox, 1);
            header.Children.Add(titleBox);
            _sectionTitleBoxes.Add(titleBox);

            TextBlock countLabel = new TextBlock();
            countLabel.FontSize = 10.5;
            countLabel.VerticalAlignment = VerticalAlignment.Center;
            countLabel.Margin = new Thickness(6, 0, 4, 0);
            countLabel.Opacity = 0.72;
            Grid.SetColumn(countLabel, 2);
            header.Children.Add(countLabel);
            _sectionCountLabels.Add(countLabel);

            Button quickAddBtn = CreateIconButton("M 7,3.2 L 7,10.8 M 3.2,7 L 10.8,7", "在此分格添加待办");
            quickAddBtn.Width = 20;
            quickAddBtn.Height = 20;
            quickAddBtn.Opacity = 0;
            int capturedIdx = sectionIndex;
            quickAddBtn.Click += delegate
            {
                AddChecklistItem(capturedIdx, string.Empty, false, true);
            };
            Grid.SetColumn(quickAddBtn, 3);
            header.Children.Add(quickAddBtn);
            _sectionQuickAddButtons.Add(quickAddBtn);

            layout.Children.Add(header);

            // Subtle hairline under section title
            Border divider = new Border();
            divider.Height = 1;
            divider.Margin = new Thickness(10, 0, 10, 0);
            divider.Opacity = 0.55;
            Grid.SetRow(divider, 1);
            layout.Children.Add(divider);
            _sectionDividers.Add(divider);

            // Scrollable checklist body
            ScrollViewer sv = new ScrollViewer();
            sv.Style = ThinScrollViewerStyle;
            sv.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            sv.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            sv.Padding = new Thickness(9, 4, 7, 6);
            Grid.SetRow(sv, 2);

            StackPanel outer = new StackPanel();
            StackPanel itemsPanel = new StackPanel();
            outer.Children.Add(itemsPanel);
            _sectionItemPanels.Add(itemsPanel);

            Button addBtn = CreateGhostTextButton("+ 添加待办");
            addBtn.HorizontalAlignment = HorizontalAlignment.Left;
            addBtn.Margin = new Thickness(1, 3, 0, 2);
            addBtn.Opacity = 0.72;
            addBtn.Click += delegate
            {
                AddChecklistItem(capturedIdx, string.Empty, false, true);
            };
            outer.Children.Add(addBtn);
            _sectionAddGhostButtons.Add(addBtn);

            sv.Content = outer;
            layout.Children.Add(sv);

            pane.MouseEnter += delegate { quickAddBtn.Opacity = 0.85; };
            pane.MouseLeave += delegate { quickAddBtn.Opacity = 0; };

            pane.Child = layout;
            return pane;
        }

        private void OnSplitterDragCompleted(object sender, DragCompletedEventArgs e)
        {
            double totalHeight = 0;
            for (int i = 0; i < _sectionRows.Count; i++)
            {
                totalHeight += Math.Max(MinSectionHeight, _sectionRows[i].ActualHeight);
            }
            if (totalHeight <= 0) return;

            int n = _sectionRows.Count;
            for (int i = 0; i < n; i++)
            {
                double h = Math.Max(MinSectionHeight, _sectionRows[i].ActualHeight);
                double w = (h / totalHeight) * n;
                if (w < 0.25) w = 0.25;
                Data.Sections[i].Weight = Math.Round(w, 3);
                _sectionRows[i].Height = new GridLength(Data.Sections[i].Weight, GridUnitType.Star);
            }
            NotifyChanged();
        }

        private void ResetSectionWeights()
        {
            for (int i = 0; i < Data.Sections.Count && i < _sectionRows.Count; i++)
            {
                Data.Sections[i].Weight = 1.0;
                _sectionRows[i].Height = new GridLength(1.0, GridUnitType.Star);
            }
            NotifyChanged();
        }

        private Border BuildAppearanceDrawer()
        {
            Border drawer = new Border();
            drawer.Margin = new Thickness(10, 0, 10, 6);
            drawer.Padding = new Thickness(10, 8, 10, 8);
            drawer.CornerRadius = new CornerRadius(10);
            drawer.BorderThickness = new Thickness(1);
            drawer.Visibility = Visibility.Collapsed;

            StackPanel stack = new StackPanel();

            _swatchPanel = new WrapPanel();
            _swatchPanel.HorizontalAlignment = HorizontalAlignment.Center;
            _swatchPanel.Margin = new Thickness(0, 0, 0, 8);
            for (int i = 0; i < ThemeCatalog.All.Length; i++)
            {
                _swatchPanel.Children.Add(CreateSwatchButton(ThemeCatalog.All[i]));
            }
            stack.Children.Add(_swatchPanel);

            Grid controlsRow = new Grid();
            controlsRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            controlsRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            controlsRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
            controlsRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            TextBlock opLabel = new TextBlock();
            opLabel.Text = "透明";
            opLabel.FontSize = 11;
            opLabel.VerticalAlignment = VerticalAlignment.Center;
            opLabel.Margin = new Thickness(0, 0, 6, 0);
            Grid.SetColumn(opLabel, 0);
            controlsRow.Children.Add(opLabel);

            _opacitySlider = new Slider();
            _opacitySlider.Minimum = 0.45;
            _opacitySlider.Maximum = 1.00;
            _opacitySlider.SmallChange = 0.02;
            _opacitySlider.LargeChange = 0.1;
            _opacitySlider.VerticalAlignment = VerticalAlignment.Center;
            _opacitySlider.Style = MinimalSliderStyle;
            _opacitySlider.ValueChanged += OnOpacitySliderChanged;
            Grid.SetColumn(_opacitySlider, 1);
            controlsRow.Children.Add(_opacitySlider);

            _opacityValueText = new TextBlock();
            _opacityValueText.FontSize = 10.5;
            _opacityValueText.VerticalAlignment = VerticalAlignment.Center;
            _opacityValueText.HorizontalAlignment = HorizontalAlignment.Right;
            _opacityValueText.Margin = new Thickness(4, 0, 8, 0);
            Grid.SetColumn(_opacityValueText, 2);
            controlsRow.Children.Add(_opacityValueText);

            StackPanel fontPanel = new StackPanel();
            fontPanel.Orientation = Orientation.Horizontal;
            fontPanel.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(fontPanel, 3);

            _btnFontDown = CreateCompactPillButton("A-");
            _btnFontDown.ToolTip = "缩小字号";
            _btnFontDown.Click += delegate { AdjustFontSize(-1.0); };

            _fontSizeValueText = new TextBlock();
            _fontSizeValueText.FontSize = 10.5;
            _fontSizeValueText.VerticalAlignment = VerticalAlignment.Center;
            _fontSizeValueText.Margin = new Thickness(4, 0, 4, 0);

            _btnFontUp = CreateCompactPillButton("A+");
            _btnFontUp.ToolTip = "放大字号";
            _btnFontUp.Click += delegate { AdjustFontSize(1.0); };

            fontPanel.Children.Add(_btnFontDown);
            fontPanel.Children.Add(_fontSizeValueText);
            fontPanel.Children.Add(_btnFontUp);
            controlsRow.Children.Add(fontPanel);

            stack.Children.Add(controlsRow);
            drawer.Child = stack;
            return drawer;
        }

        private Border BuildConfirmBar()
        {
            Border bar = new Border();
            bar.Margin = new Thickness(10, 0, 10, 6);
            bar.Padding = new Thickness(10, 7, 8, 7);
            bar.CornerRadius = new CornerRadius(10);
            bar.BorderThickness = new Thickness(1);
            bar.Visibility = Visibility.Collapsed;

            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _confirmPromptText = new TextBlock();
            _confirmPromptText.Text = "收起或删除此便签？";
            _confirmPromptText.FontSize = 11.5;
            _confirmPromptText.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(_confirmPromptText, 0);
            g.Children.Add(_confirmPromptText);

            StackPanel actions = new StackPanel();
            actions.Orientation = Orientation.Horizontal;
            Grid.SetColumn(actions, 1);

            _btnConfirmHide = CreateCompactPillButton("隐藏");
            _btnConfirmHide.Margin = new Thickness(0, 0, 4, 0);
            _btnConfirmHide.Click += delegate
            {
                ToggleConfirmBar(false);
                if (HideRequested != null) HideRequested(this);
            };

            _btnConfirmDelete = CreateCompactPillButton("删除");
            _btnConfirmDelete.Margin = new Thickness(0, 0, 4, 0);
            _btnConfirmDelete.Click += delegate
            {
                ToggleConfirmBar(false);
                if (DeleteRequested != null) DeleteRequested(this);
            };

            _btnConfirmCancel = CreateCompactPillButton("取消");
            _btnConfirmCancel.Click += delegate { ToggleConfirmBar(false); };

            actions.Children.Add(_btnConfirmHide);
            actions.Children.Add(_btnConfirmDelete);
            actions.Children.Add(_btnConfirmCancel);
            g.Children.Add(actions);

            bar.Child = g;
            return bar;
        }

        private Button CreateIconButton(string pathData, string tooltip)
        {
            Button btn = new Button();
            btn.Width = 28;
            btn.Height = 28;
            btn.Margin = new Thickness(1.5, 0, 1.5, 0);
            btn.Cursor = Cursors.Hand;
            btn.ToolTip = tooltip;
            btn.FocusVisualStyle = null;
            btn.Background = Brushes.Transparent;
            btn.BorderThickness = new Thickness(0);

            Path icon = new Path();
            icon.Width = 15;
            icon.Height = 15;
            icon.Stretch = Stretch.Uniform;
            icon.Data = Geometry.Parse(pathData);
            icon.StrokeThickness = 1.55;
            icon.StrokeStartLineCap = PenLineCap.Round;
            icon.StrokeEndLineCap = PenLineCap.Round;
            icon.StrokeLineJoin = PenLineJoin.Round;
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            icon.VerticalAlignment = VerticalAlignment.Center;

            btn.Content = icon;
            btn.Template = BuildRoundedButtonTemplate(7);
            return btn;
        }

        private Button CreateCompactPillButton(string text)
        {
            Button btn = new Button();
            btn.Content = text;
            btn.FontSize = 11;
            btn.Padding = new Thickness(7, 2.5, 7, 2.5);
            btn.Cursor = Cursors.Hand;
            btn.FocusVisualStyle = null;
            btn.Background = Brushes.Transparent;
            btn.BorderThickness = new Thickness(0);
            btn.Template = BuildRoundedButtonTemplate(6);
            return btn;
        }

        private Button CreateGhostTextButton(string text)
        {
            Button btn = new Button();
            btn.Content = text;
            btn.FontSize = 11.5;
            btn.Padding = new Thickness(5, 2.5, 7, 2.5);
            btn.Cursor = Cursors.Hand;
            btn.FocusVisualStyle = null;
            btn.Background = Brushes.Transparent;
            btn.BorderThickness = new Thickness(0);
            btn.Template = BuildRoundedButtonTemplate(6);
            return btn;
        }

        private Button CreateSwatchButton(NoteTheme theme)
        {
            Button btn = new Button();
            btn.Width = 24;
            btn.Height = 24;
            btn.Margin = new Thickness(4, 0, 4, 0);
            btn.Cursor = Cursors.Hand;
            btn.ToolTip = theme.DisplayName;
            btn.Tag = theme.Id;
            btn.FocusVisualStyle = null;
            btn.Background = Brushes.Transparent;
            btn.BorderThickness = new Thickness(0);

            Grid g = new Grid();
            Ellipse ring = new Ellipse();
            ring.Width = 22;
            ring.Height = 22;
            ring.StrokeThickness = 1.8;
            ring.Stroke = Brushes.Transparent;

            Ellipse dot = new Ellipse();
            dot.Width = 16;
            dot.Height = 16;
            dot.Fill = theme.SwatchBrush;
            dot.Stroke = theme.BorderBrush;
            dot.StrokeThickness = 1;

            g.Children.Add(ring);
            g.Children.Add(dot);
            btn.Content = g;
            btn.Template = BuildPlainButtonTemplate();

            btn.Click += delegate { SelectTheme(theme.Id); };
            return btn;
        }

        private void AddResizeThumbs(Grid root)
        {
            double edge = 7.0;
            double corner = 12.0;

            AddThumb(root, HorizontalAlignment.Left, VerticalAlignment.Stretch, edge, double.NaN, new Thickness(LeftOuterMargin - 3, ShadowMargin + corner, 0, ShadowMargin + corner), Cursors.SizeWE, -1, 0);
            AddThumb(root, HorizontalAlignment.Right, VerticalAlignment.Stretch, edge, double.NaN, new Thickness(0, ShadowMargin + corner, ShadowMargin - 3, ShadowMargin + corner), Cursors.SizeWE, 1, 0);
            AddThumb(root, HorizontalAlignment.Stretch, VerticalAlignment.Top, double.NaN, edge, new Thickness(LeftOuterMargin + corner, ShadowMargin - 3, ShadowMargin + corner, 0), Cursors.SizeNS, 0, -1);
            AddThumb(root, HorizontalAlignment.Stretch, VerticalAlignment.Bottom, double.NaN, edge, new Thickness(LeftOuterMargin + corner, 0, ShadowMargin + corner, ShadowMargin - 3), Cursors.SizeNS, 0, 1);

            AddThumb(root, HorizontalAlignment.Left, VerticalAlignment.Top, corner, corner, new Thickness(LeftOuterMargin - 3, ShadowMargin - 3, 0, 0), Cursors.SizeNWSE, -1, -1);
            AddThumb(root, HorizontalAlignment.Right, VerticalAlignment.Top, corner, corner, new Thickness(0, ShadowMargin - 3, ShadowMargin - 3, 0), Cursors.SizeNESW, 1, -1);
            AddThumb(root, HorizontalAlignment.Left, VerticalAlignment.Bottom, corner, corner, new Thickness(LeftOuterMargin - 3, 0, 0, ShadowMargin - 3), Cursors.SizeNESW, -1, 1);
            AddThumb(root, HorizontalAlignment.Right, VerticalAlignment.Bottom, corner, corner, new Thickness(0, 0, ShadowMargin - 3, ShadowMargin - 3), Cursors.SizeNWSE, 1, 1);
        }

        private void AddThumb(Grid root, HorizontalAlignment hAlign, VerticalAlignment vAlign, double w, double h, Thickness margin, Cursor cursor, int dxSign, int dySign)
        {
            Thumb thumb = new Thumb();
            thumb.HorizontalAlignment = hAlign;
            thumb.VerticalAlignment = vAlign;
            if (!double.IsNaN(w)) thumb.Width = w;
            if (!double.IsNaN(h)) thumb.Height = h;
            thumb.Margin = margin;
            thumb.Cursor = cursor;
            thumb.Opacity = 0;

            thumb.DragDelta += delegate(object sender, DragDeltaEventArgs e)
            {
                double minW = MinCardWidth + LeftOuterMargin + ShadowMargin;
                double minH = MinCardHeight + ShadowMargin * 2;

                if (dxSign > 0)
                {
                    Width = Math.Max(minW, Width + e.HorizontalChange);
                }
                else if (dxSign < 0)
                {
                    double nextW = Math.Max(minW, Width - e.HorizontalChange);
                    double delta = Width - nextW;
                    Left += delta;
                    Width = nextW;
                }

                if (dySign > 0)
                {
                    Height = Math.Max(minH, Height + e.VerticalChange);
                }
                else if (dySign < 0)
                {
                    double nextH = Math.Max(minH, Height - e.VerticalChange);
                    double delta = Height - nextH;
                    Top += delta;
                    Height = nextH;
                }
            };

            _resizeThumbs.Add(thumb);
            root.Children.Add(thumb);
        }

        private void SyncFromData()
        {
            _opacitySlider.Value = Data.Opacity;
            ApplyOpacity(Data.Opacity);
            ApplyFontSize(Data.FontSize);
            RebuildAllSectionsItems();
            UpdateToolButtonHighlights();
            UpdateAllCounts();
        }

        private void ApplyTheme()
        {
            _theme = ThemeCatalog.Get(Data.ThemeId);
            _cardBorder.Background = _theme.BackgroundBrush;
            _cardBorder.BorderBrush = _theme.BorderBrush;
            _shadowEffect.Color = _theme.ShadowColor;
            _shadowEffect.Opacity = _theme.ShadowOpacity;
            _topAccentLine.Background = _theme.SurfaceTintBrush;
            _dragPill.Background = _theme.MutedInkBrush;
            _pinnedIdleDot.Fill = _theme.AccentBrush;

            // Left-side collapse ear styling
            _sideCollapseEar.Background = _theme.BackgroundBrush;
            _sideCollapseEar.BorderBrush = _theme.BorderBrush;
            _sideEarShadow.Color = _theme.ShadowColor;
            _sideEarShadow.Opacity = Math.Min(0.32, _theme.ShadowOpacity);
            _sideEarChevron.Stroke = _theme.MutedInkBrush;

            // Collapsed tail styling
            _tailBorder.Background = _theme.PaneBackgroundBrush;
            _tailBorder.BorderBrush = _theme.BorderBrush;
            _tailShadow.Color = _theme.ShadowColor;
            _tailShadow.Opacity = Math.Min(0.40, _theme.ShadowOpacity + 0.06);
            _tailChevron.Stroke = _theme.AccentBrush;
            _tailCountText.Foreground = _theme.MutedInkBrush;
            _tailAccentBar.Background = _theme.AccentBrush;

            _appearanceDrawer.Background = _theme.SurfaceTintBrush;
            _appearanceDrawer.BorderBrush = _theme.BorderBrush;
            _confirmBar.Background = _theme.SurfaceTintBrush;
            _confirmBar.BorderBrush = _theme.BorderBrush;
            _confirmPromptText.Foreground = _theme.InkBrush;

            _statusText.Foreground = _theme.MutedInkBrush;
            _resizeGripPath.Stroke = _theme.MutedInkBrush;

            Resources["BtnHoverBg"] = _theme.HoverFillBrush;
            Resources["ScrollThumbBg"] = new SolidColorBrush(Color.FromArgb(72, _theme.MutedInk.R, _theme.MutedInk.G, _theme.MutedInk.B));
            Resources["ScrollThumbHoverBg"] = new SolidColorBrush(Color.FromArgb(135, _theme.MutedInk.R, _theme.MutedInk.G, _theme.MutedInk.B));
            Resources["SliderTrackBg"] = new SolidColorBrush(Color.FromArgb(65, _theme.MutedInk.R, _theme.MutedInk.G, _theme.MutedInk.B));
            Resources["SliderThumbBg"] = _theme.AccentBrush;
            Resources["SplitterPillBg"] = new SolidColorBrush(Color.FromArgb(115, _theme.MutedInk.R, _theme.MutedInk.G, _theme.MutedInk.B));

            StyleCompactButton(_btnFontDown, false);
            StyleCompactButton(_btnFontUp, false);
            StyleCompactButton(_btnConfirmHide, false);
            StyleCompactButton(_btnConfirmDelete, true);
            StyleCompactButton(_btnConfirmCancel, false);

            StackPanel drawerStack = _appearanceDrawer.Child as StackPanel;
            if (drawerStack != null && drawerStack.Children.Count > 1)
            {
                Grid row = drawerStack.Children[1] as Grid;
                if (row != null)
                {
                    foreach (UIElement el in row.Children)
                    {
                        TextBlock tb = el as TextBlock;
                        if (tb != null) tb.Foreground = _theme.MutedInkBrush;
                    }
                }
            }
            _fontSizeValueText.Foreground = _theme.MutedInkBrush;

            // Swatch active ring
            foreach (UIElement el in _swatchPanel.Children)
            {
                Button sw = el as Button;
                if (sw == null) continue;
                string id = sw.Tag as string;
                Grid g = sw.Content as Grid;
                if (g != null && g.Children.Count > 0)
                {
                    Ellipse ring = g.Children[0] as Ellipse;
                    if (ring != null)
                    {
                        ring.Stroke = string.Equals(id, _theme.Id, StringComparison.OrdinalIgnoreCase)
                            ? _theme.AccentBrush
                            : Brushes.Transparent;
                    }
                }
            }

            // Style each section pane
            for (int i = 0; i < _sectionPaneBorders.Count; i++)
            {
                _sectionPaneBorders[i].Background = _theme.PaneBackgroundBrush;
                _sectionPaneBorders[i].BorderBrush = _theme.PaneBorderBrush;
                _sectionDividers[i].Background = _theme.PaneBorderBrush;
                _sectionAccentPills[i].Background = GetSectionAccentBrush(i);
                _sectionTitleBoxes[i].Foreground = _theme.InkBrush;
                _sectionTitleBoxes[i].CaretBrush = _theme.AccentBrush;
                _sectionTitleBoxes[i].SelectionBrush = _theme.SelectionFillBrush;
                _sectionCountLabels[i].Foreground = _theme.MutedInkBrush;
                SetIconButtonStroke(_sectionQuickAddButtons[i], _theme.MutedInkBrush);
                _sectionAddGhostButtons[i].Foreground = _theme.MutedInkBrush;
            }

            UpdateToolButtonHighlights();
            RebuildAllSectionsItems();
        }

        private Brush GetSectionAccentBrush(int sectionIndex)
        {
            // Calm, subtle tonal progression across the 3 compartments
            if (sectionIndex == 0)
            {
                return _theme.AccentBrush;
            }
            if (sectionIndex == 1)
            {
                return new SolidColorBrush(Color.FromArgb(165, _theme.MutedInk.R, _theme.MutedInk.G, _theme.MutedInk.B));
            }
            return new SolidColorBrush(Color.FromArgb(225, _theme.Accent.R, _theme.Accent.G, _theme.Accent.B));
        }

        private void StyleCompactButton(Button btn, bool isDanger)
        {
            if (btn == null) return;
            if (isDanger)
            {
                btn.Foreground = new SolidColorBrush(_theme.IsDark
                    ? Color.FromRgb(235, 118, 118)
                    : Color.FromRgb(186, 66, 66));
            }
            else
            {
                btn.Foreground = _theme.InkBrush;
            }
        }

        private void UpdateToolButtonHighlights()
        {
            SetIconButtonStroke(_btnNew, _theme.MutedInkBrush);
            SetIconButtonStroke(_btnPin, Data.Topmost ? _theme.AccentBrush : _theme.MutedInkBrush);
            SetIconButtonStroke(_btnAppearance, _isAppearanceOpen ? _theme.AccentBrush : _theme.MutedInkBrush);
            SetIconButtonStroke(_btnClose, _theme.MutedInkBrush);
        }

        private static void SetIconButtonStroke(Button btn, Brush brush)
        {
            if (btn == null) return;
            Path p = btn.Content as Path;
            if (p != null) p.Stroke = brush;
        }

        private void ApplyOpacity(double value)
        {
            double clamped = Math.Max(0.45, Math.Min(1.0, value));
            _cardBorder.Opacity = clamped;
            _sideCollapseEar.Opacity = clamped;
            _tailBorder.Opacity = Math.Max(0.88, clamped);
            _opacityValueText.Text = ((int)Math.Round(clamped * 100)).ToString() + "%";
        }

        private void ApplyFontSize(double size)
        {
            double clamped = Math.Max(11.0, Math.Min(22.0, size));
            Data.FontSize = clamped;
            _fontSizeValueText.Text = ((int)Math.Round(clamped)).ToString();

            double titleSize = Math.Max(11.5, clamped - 1.0);
            for (int i = 0; i < _sectionTitleBoxes.Count; i++)
            {
                _sectionTitleBoxes[i].FontSize = titleSize;
            }

            RebuildAllSectionsItems();
        }

        private void SelectTheme(string themeId)
        {
            if (string.Equals(Data.ThemeId, themeId, StringComparison.OrdinalIgnoreCase)) return;
            Data.ThemeId = themeId;
            ApplyTheme();
            NotifyChanged();
        }

        private void AdjustFontSize(double delta)
        {
            double next = Math.Max(11.0, Math.Min(22.0, Data.FontSize + delta));
            if (Math.Abs(next - Data.FontSize) < 0.1) return;
            ApplyFontSize(next);
            NotifyChanged();
        }

        public void ToggleTopmost()
        {
            Data.Topmost = !Data.Topmost;
            if (!Data.Collapsed)
            {
                Topmost = Data.Topmost;
            }
            UpdateToolButtonHighlights();
            UpdateHeaderVisualState(IsMouseOver, false);
            NotifyChanged();
        }

        // --- Right-Edge Collapse & Expand ---
        public void CollapseToRightEdge()
        {
            if (Data.Collapsed) return;
            if (_isAppearanceOpen) ToggleAppearanceDrawer(false);
            if (_isConfirmOpen) ToggleConfirmBar(false);

            // Capture current expanded coordinates before collapsing
            Data.Left = Left;
            Data.Top = Top;
            Data.Width = Math.Max(MinCardWidth, ActualWidth - LeftOuterMargin - ShadowMargin);
            Data.Height = Math.Max(MinCardHeight, ActualHeight - ShadowMargin * 2);
            Data.Collapsed = true;

            ApplyCollapsedPresentation(true);
            NotifyChanged();
        }

        public void ExpandFromRightEdge()
        {
            if (!Data.Collapsed) return;
            Data.Collapsed = false;

            _isTransitioningCollapse = true;
            try
            {
                _tailBorder.Visibility = Visibility.Collapsed;
                _cardBorder.Visibility = Visibility.Visible;
                _sideCollapseEar.Visibility = Visibility.Visible;
                for (int i = 0; i < _resizeThumbs.Count; i++)
                {
                    _resizeThumbs[i].Visibility = Visibility.Visible;
                }

                Rect screenWork = GetCurrentMonitorWorkAreaDip();
                double targetW = Math.Max(MinCardWidth, Data.Width) + LeftOuterMargin + ShadowMargin;
                double targetH = Math.Max(MinCardHeight, Data.Height) + ShadowMargin * 2;
                double targetLeft = Data.Left;
                double targetTop = Data.Top;

                // Ensure expanded card sits comfortably inside the current monitor
                if (targetLeft + targetW - ShadowMargin > screenWork.Right + 6)
                {
                    targetLeft = screenWork.Right - targetW + ShadowMargin - 6;
                }
                if (targetLeft < screenWork.Left - ShadowMargin)
                {
                    targetLeft = screenWork.Left;
                }
                if (targetTop + targetH > screenWork.Bottom + ShadowMargin)
                {
                    targetTop = Math.Max(screenWork.Top, screenWork.Bottom - targetH + ShadowMargin);
                }
                if (targetTop < screenWork.Top - ShadowMargin)
                {
                    targetTop = screenWork.Top;
                }

                Width = targetW;
                Height = targetH;
                Left = targetLeft;
                Top = targetTop;
                Topmost = Data.Topmost;
            }
            finally
            {
                _isTransitioningCollapse = false;
            }

            DoubleAnimation fadeIn = new DoubleAnimation(Math.Max(0.55, Data.Opacity * 0.65), Data.Opacity, new Duration(TimeSpan.FromMilliseconds(150)));
            fadeIn.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut };
            _cardBorder.BeginAnimation(UIElement.OpacityProperty, fadeIn);
            _sideCollapseEar.BeginAnimation(UIElement.OpacityProperty, fadeIn);

            Activate();
            UpdateHeaderVisualState(IsMouseOver, true);
            NotifyChanged();
        }

        private void ApplyCollapsedPresentation(bool animate)
        {
            _isTransitioningCollapse = true;
            try
            {
                Rect screenWork = GetCurrentMonitorWorkAreaDip();

                _cardBorder.Visibility = Visibility.Collapsed;
                _sideCollapseEar.Visibility = Visibility.Collapsed;
                for (int i = 0; i < _resizeThumbs.Count; i++)
                {
                    _resizeThumbs[i].Visibility = Visibility.Collapsed;
                }
                _tailBorder.Visibility = Visibility.Visible;

                double winW = TailWidth + TailLeftShadowPad;
                double winH = TailHeight + TailVertShadowPad * 2;

                // Restore user's dragged tail height if saved, otherwise align with vertical center (same level as left ear)
                double expandedH = Math.Max(MinCardHeight, Data.Height) + ShadowMargin * 2;
                double desiredTop = (Data.TailTop >= 0) ? Data.TailTop : (Data.Top + (expandedH - winH) / 2.0);
                double minTop = screenWork.Top + 8;
                double maxTop = Math.Max(minTop, screenWork.Bottom - winH - 8);
                double tailTop = Math.Max(minTop, Math.Min(maxTop, desiredTop));

                Width = winW;
                Height = winH;
                Left = screenWork.Right - winW;
                Top = tailTop;
                // Keep tail topmost while tucked away so it's always reachable above maximized windows
                Topmost = true;
            }
            finally
            {
                _isTransitioningCollapse = false;
            }

            UpdateAllCounts();
            if (animate)
            {
                DoubleAnimation fadeIn = new DoubleAnimation(0.4, Math.Max(0.86, Data.Opacity), new Duration(TimeSpan.FromMilliseconds(150)));
                fadeIn.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut };
                _tailBorder.BeginAnimation(UIElement.OpacityProperty, fadeIn);
            }
        }

        private Rect GetCurrentMonitorWorkAreaDip()
        {
            try
            {
                double scaleX = 1.0;
                double scaleY = 1.0;
                PresentationSource src = PresentationSource.FromVisual(this);
                if (src != null && src.CompositionTarget != null)
                {
                    Matrix m = src.CompositionTarget.TransformToDevice;
                    scaleX = m.M11;
                    scaleY = m.M22;
                }

                int pxLeft = (int)Math.Round(Left * scaleX);
                int pxTop = (int)Math.Round(Top * scaleY);
                int pxWidth = Math.Max(1, (int)Math.Round(Math.Max(100, ActualWidth > 0 ? ActualWidth : Width) * scaleX));
                int pxHeight = Math.Max(1, (int)Math.Round(Math.Max(100, ActualHeight > 0 ? ActualHeight : Height) * scaleY));

                WinForms.Screen screen = WinForms.Screen.FromRectangle(new System.Drawing.Rectangle(pxLeft, pxTop, pxWidth, pxHeight));
                System.Drawing.Rectangle wa = screen.WorkingArea;
                return new Rect(wa.Left / scaleX, wa.Top / scaleY, wa.Width / scaleX, wa.Height / scaleY);
            }
            catch
            {
                return SystemParameters.WorkArea;
            }
        }

        private void OnTailMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            Activate();
            _tailMouseDown = true;
            _tailDragged = false;
            NativePoint pt;
            if (GetCursorPos(out pt))
            {
                _tailDragStartScreenY = pt.Y;
            }
            else
            {
                _tailDragStartScreenY = PointToScreen(e.GetPosition(this)).Y;
            }
            _tailDragStartWindowTop = Top;
            Mouse.Capture(_tailBorder, CaptureMode.Element);
            e.Handled = true;
        }

        private void OnTailMouseMove(object sender, MouseEventArgs e)
        {
            if (!_tailMouseDown) return;
            if (e.LeftButton != MouseButtonState.Pressed)
            {
                _tailMouseDown = false;
                _tailDragged = false;
                if (Mouse.Captured == _tailBorder) Mouse.Capture(null);
                return;
            }
            double curY;
            NativePoint pt;
            if (GetCursorPos(out pt))
            {
                curY = pt.Y;
            }
            else
            {
                curY = PointToScreen(e.GetPosition(this)).Y;
            }

            double scaleY = 1.0;
            PresentationSource src = PresentationSource.FromVisual(this);
            if (src != null && src.CompositionTarget != null)
            {
                scaleY = src.CompositionTarget.TransformToDevice.M22;
            }

            double dyDip = (curY - _tailDragStartScreenY) / scaleY;
            if (Math.Abs(dyDip) >= 4.0)
            {
                _tailDragged = true;
                Rect wa = GetCurrentMonitorWorkAreaDip();
                double minTop = wa.Top + 8;
                double maxTop = Math.Max(minTop, wa.Bottom - Height - 8);
                Top = Math.Max(minTop, Math.Min(maxTop, _tailDragStartWindowTop + dyDip));
            }
        }

        private void OnTailMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (!_tailMouseDown) return;
            bool wasDragged = _tailDragged;
            _tailMouseDown = false;
            _tailDragged = false;
            if (Mouse.Captured == _tailBorder)
            {
                Mouse.Capture(null);
            }
            e.Handled = true;

            if (wasDragged)
            {
                Data.TailTop = Top;
                NotifyChanged();
            }
            else
            {
                ExpandFromRightEdge();
            }
        }

        // --- Section Checklist Rendering ---
        private void RebuildAllSectionsItems()
        {
            for (int i = 0; i < Data.Sections.Count && i < _sectionItemPanels.Count; i++)
            {
                RebuildSectionItems(i);
            }
            UpdateAllCounts();
        }

        private void RebuildSectionItems(int sectionIndex)
        {
            if (sectionIndex < 0 || sectionIndex >= Data.Sections.Count || sectionIndex >= _sectionItemPanels.Count) return;
            NoteSectionData sec = Data.Sections[sectionIndex];
            StackPanel panel = _sectionItemPanels[sectionIndex];
            panel.Children.Clear();

            if (sec.Items == null) sec.Items = new List<ChecklistItemData>();
            for (int i = 0; i < sec.Items.Count; i++)
            {
                panel.Children.Add(BuildChecklistRow(sectionIndex, sec, sec.Items[i]));
            }
            UpdateAllCounts();
        }

        private Grid BuildChecklistRow(int sectionIndex, NoteSectionData sec, ChecklistItemData item)
        {
            Grid row = new Grid();
            row.Margin = new Thickness(0, 1.5, 0, 1.5);
            row.Background = Brushes.Transparent;
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(20) });

            Button checkBtn = new Button();
            checkBtn.Width = 16;
            checkBtn.Height = 16;
            checkBtn.Margin = new Thickness(1, 3.5, 0, 0);
            checkBtn.VerticalAlignment = VerticalAlignment.Top;
            checkBtn.HorizontalAlignment = HorizontalAlignment.Left;
            checkBtn.Cursor = Cursors.Hand;
            checkBtn.FocusVisualStyle = null;
            checkBtn.Template = BuildPlainButtonTemplate();

            Border box = new Border();
            box.Width = 15;
            box.Height = 15;
            box.CornerRadius = new CornerRadius(4.5);
            box.BorderThickness = new Thickness(1.35);

            Path checkMark = new Path();
            checkMark.Data = Geometry.Parse("M 1.5,5.2 L 4.3,8.0 L 9.5,2.2");
            checkMark.Width = 9.0;
            checkMark.Height = 8.0;
            checkMark.Stretch = Stretch.Uniform;
            checkMark.HorizontalAlignment = HorizontalAlignment.Center;
            checkMark.VerticalAlignment = VerticalAlignment.Center;
            checkMark.StrokeThickness = 1.85;
            checkMark.StrokeStartLineCap = PenLineCap.Round;
            checkMark.StrokeEndLineCap = PenLineCap.Round;
            checkMark.StrokeLineJoin = PenLineJoin.Round;
            checkMark.Stroke = _theme.IsDark ? _theme.BackgroundBrush : Brushes.White;

            box.Child = checkMark;
            checkBtn.Content = box;
            Grid.SetColumn(checkBtn, 0);
            row.Children.Add(checkBtn);

            TextBox tb = new TextBox();
            tb.Text = item.Text ?? string.Empty;
            tb.FontSize = Data.FontSize;
            tb.TextWrapping = TextWrapping.Wrap;
            tb.AcceptsReturn = false;
            tb.BorderThickness = new Thickness(0);
            tb.Background = Brushes.Transparent;
            tb.CaretBrush = _theme.AccentBrush;
            tb.SelectionBrush = _theme.SelectionFillBrush;
            tb.Padding = new Thickness(1, 0.5, 2, 1.5);
            tb.VerticalAlignment = VerticalAlignment.Center;
            tb.FocusVisualStyle = null;
            TextBlock.SetLineHeight(tb, Math.Round(Data.FontSize * 1.46));
            Grid.SetColumn(tb, 1);
            row.Children.Add(tb);

            // Context menu on todo item for moving across compartments (e.g., 今日目标 -> 昨天收尾)
            ContextMenu ctx = new ContextMenu();
            for (int targetIdx = 0; targetIdx < Data.Sections.Count; targetIdx++)
            {
                if (targetIdx == sectionIndex) continue;
                int dest = targetIdx;
                MenuItem moveItem = new MenuItem();
                moveItem.Header = "移至「" + (Data.Sections[dest].Title ?? "待办") + "」";
                moveItem.Click += delegate { MoveChecklistItem(sectionIndex, dest, item); };
                ctx.Items.Add(moveItem);
            }
            ctx.Items.Add(new Separator());
            MenuItem delCtx = new MenuItem();
            delCtx.Header = "删除此项";
            delCtx.Click += delegate { RemoveChecklistItem(sectionIndex, item); };
            ctx.Items.Add(delCtx);
            tb.ContextMenu = ctx;
            row.ContextMenu = ctx;

            Button delBtn = CreateIconButton("M 4.5,4.5 L 9.5,9.5 M 9.5,4.5 L 4.5,9.5", "删除此项");
            delBtn.Width = 19;
            delBtn.Height = 19;
            delBtn.VerticalAlignment = VerticalAlignment.Top;
            delBtn.Margin = new Thickness(0, 1.5, 0, 0);
            delBtn.Opacity = 0;
            SetIconButtonStroke(delBtn, _theme.MutedInkBrush);
            Grid.SetColumn(delBtn, 2);
            row.Children.Add(delBtn);

            Action applyRowVisual = delegate
            {
                if (item.Done)
                {
                    box.Background = _theme.AccentBrush;
                    box.BorderBrush = _theme.AccentBrush;
                    checkMark.Visibility = Visibility.Visible;
                    tb.Foreground = _theme.MutedInkBrush;
                    tb.TextDecorations = TextDecorations.Strikethrough;
                }
                else
                {
                    box.Background = Brushes.Transparent;
                    box.BorderBrush = _theme.MutedInkBrush;
                    checkMark.Visibility = Visibility.Collapsed;
                    tb.Foreground = _theme.InkBrush;
                    tb.TextDecorations = null;
                }
            };
            applyRowVisual();

            checkBtn.Click += delegate
            {
                item.Done = !item.Done;
                applyRowVisual();
                UpdateAllCounts();
                NotifyChanged();
            };

            tb.TextChanged += delegate
            {
                item.Text = tb.Text;
                UpdateAllCounts();
                NotifyChanged();
            };

            tb.PreviewKeyDown += delegate(object s, KeyEventArgs e)
            {
                int idx = sec.Items.IndexOf(item);
                if (e.Key == Key.Enter)
                {
                    e.Handled = true;
                    ChecklistItemData next = new ChecklistItemData(string.Empty, false);
                    int insertAt = idx >= 0 ? idx + 1 : sec.Items.Count;
                    sec.Items.Insert(insertAt, next);
                    RebuildSectionItems(sectionIndex);
                    FocusChecklistItem(sectionIndex, insertAt);
                    NotifyChanged();
                }
                else if (e.Key == Key.Back && string.IsNullOrEmpty(tb.Text))
                {
                    e.Handled = true;
                    if (idx >= 0)
                    {
                        sec.Items.RemoveAt(idx);
                        RebuildSectionItems(sectionIndex);
                        if (sec.Items.Count > 0)
                        {
                            FocusChecklistItem(sectionIndex, Math.Max(0, idx - 1));
                        }
                        NotifyChanged();
                    }
                }
                else if (e.Key == Key.Up && idx > 0)
                {
                    e.Handled = true;
                    FocusChecklistItem(sectionIndex, idx - 1);
                }
                else if (e.Key == Key.Down && idx >= 0 && idx < sec.Items.Count - 1)
                {
                    e.Handled = true;
                    FocusChecklistItem(sectionIndex, idx + 1);
                }
            };

            delBtn.Click += delegate { RemoveChecklistItem(sectionIndex, item); };

            row.MouseEnter += delegate { delBtn.Opacity = 0.78; };
            row.MouseLeave += delegate { delBtn.Opacity = 0; };

            return row;
        }

        private void AddChecklistItem(int sectionIndex, string text, bool done, bool focus)
        {
            if (sectionIndex < 0 || sectionIndex >= Data.Sections.Count) return;
            NoteSectionData sec = Data.Sections[sectionIndex];
            sec.Items.Add(new ChecklistItemData(text, done));
            RebuildSectionItems(sectionIndex);
            if (focus) FocusChecklistItem(sectionIndex, sec.Items.Count - 1);
            NotifyChanged();
        }

        private void RemoveChecklistItem(int sectionIndex, ChecklistItemData item)
        {
            if (sectionIndex < 0 || sectionIndex >= Data.Sections.Count) return;
            NoteSectionData sec = Data.Sections[sectionIndex];
            if (sec.Items.Remove(item))
            {
                RebuildSectionItems(sectionIndex);
                NotifyChanged();
            }
        }

        private void MoveChecklistItem(int fromSection, int toSection, ChecklistItemData item)
        {
            if (fromSection < 0 || fromSection >= Data.Sections.Count) return;
            if (toSection < 0 || toSection >= Data.Sections.Count || fromSection == toSection) return;
            if (Data.Sections[fromSection].Items.Remove(item))
            {
                Data.Sections[toSection].Items.Add(item);
                RebuildSectionItems(fromSection);
                RebuildSectionItems(toSection);
                NotifyChanged();
            }
        }

        private void FocusChecklistItem(int sectionIndex, int itemIndex)
        {
            if (sectionIndex < 0 || sectionIndex >= _sectionItemPanels.Count) return;
            StackPanel panel = _sectionItemPanels[sectionIndex];
            if (itemIndex < 0 || itemIndex >= panel.Children.Count) return;
            Grid row = panel.Children[itemIndex] as Grid;
            if (row != null && row.Children.Count > 1)
            {
                TextBox tb = row.Children[1] as TextBox;
                if (tb != null)
                {
                    tb.Focus();
                    tb.CaretIndex = tb.Text.Length;
                }
            }
        }

        public void FocusEditor()
        {
            if (Data.Collapsed) ExpandFromRightEdge();
            if (Data.Sections.Count > 0)
            {
                if (Data.Sections[0].Items.Count == 0)
                {
                    AddChecklistItem(0, string.Empty, false, true);
                }
                else
                {
                    FocusChecklistItem(0, Data.Sections[0].Items.Count - 1);
                }
            }
        }

        private void ToggleAppearanceDrawer(bool open)
        {
            _isAppearanceOpen = open;
            if (open && _isConfirmOpen) ToggleConfirmBar(false);
            _appearanceDrawer.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            UpdateToolButtonHighlights();
            UpdateHeaderVisualState(IsMouseOver || open, false);
        }

        private void ToggleConfirmBar(bool open)
        {
            _isConfirmOpen = open;
            if (open && _isAppearanceOpen) ToggleAppearanceDrawer(false);
            _confirmBar.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            UpdateHeaderVisualState(IsMouseOver || open, false);
        }

        private void OnCloseButtonClicked()
        {
            if (Data.IsEmpty())
            {
                if (DeleteRequested != null) DeleteRequested(this);
            }
            else
            {
                ToggleConfirmBar(!_isConfirmOpen);
            }
        }

        private void OnHeaderMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left)
            {
                DependencyObject src = e.OriginalSource as DependencyObject;
                while (src != null && src != _headerGrid)
                {
                    if (src is Button) return;
                    src = VisualTreeHelper.GetParent(src);
                }

                try { DragMove(); } catch { }
            }
        }

        private void OnOpacitySliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_isInitializing) return;
            Data.Opacity = Math.Round(e.NewValue, 2);
            ApplyOpacity(Data.Opacity);
            NotifyChanged();
        }

        private void OnWindowLocationOrSizeChanged(object sender, EventArgs e)
        {
            if (_isInitializing || _isTransitioningCollapse || Data.Collapsed) return;
            if (!double.IsNaN(Left) && !double.IsNaN(Top))
            {
                Data.Left = Left;
                Data.Top = Top;
            }
            if (ActualWidth > LeftOuterMargin + ShadowMargin && ActualHeight > ShadowMargin * 2)
            {
                Data.Width = Math.Max(MinCardWidth, ActualWidth - LeftOuterMargin - ShadowMargin);
                Data.Height = Math.Max(MinCardHeight, ActualHeight - ShadowMargin * 2);
            }
            NotifyChanged();
        }

        private void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
        {
            ModifierKeys mods = Keyboard.Modifiers;
            if ((mods & ModifierKeys.Control) == ModifierKeys.Control)
            {
                if (e.Key == Key.N)
                {
                    e.Handled = true;
                    if (NewNoteRequested != null) NewNoteRequested(this);
                }
                else if (e.Key == Key.T)
                {
                    e.Handled = true;
                    ToggleTopmost();
                }
                else if (e.Key == Key.H)
                {
                    e.Handled = true;
                    if (Data.Collapsed) ExpandFromRightEdge();
                    else CollapseToRightEdge();
                }
                else if (e.Key == Key.OemPlus || e.Key == Key.Add)
                {
                    e.Handled = true;
                    AdjustFontSize(1.0);
                }
                else if (e.Key == Key.OemMinus || e.Key == Key.Subtract)
                {
                    e.Handled = true;
                    AdjustFontSize(-1.0);
                }
                else if (e.Key == Key.W)
                {
                    e.Handled = true;
                    OnCloseButtonClicked();
                }
            }
            else if (e.Key == Key.Escape)
            {
                if (_isAppearanceOpen)
                {
                    e.Handled = true;
                    ToggleAppearanceDrawer(false);
                }
                else if (_isConfirmOpen)
                {
                    e.Handled = true;
                    ToggleConfirmBar(false);
                }
            }
        }

        private void OnWindowPreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (Data.Collapsed) return;
            ModifierKeys mods = Keyboard.Modifiers;
            if ((mods & ModifierKeys.Control) == ModifierKeys.Control)
            {
                e.Handled = true;
                AdjustFontSize(e.Delta > 0 ? 1.0 : -1.0);
            }
            else if ((mods & ModifierKeys.Alt) == ModifierKeys.Alt)
            {
                e.Handled = true;
                double next = Math.Max(0.45, Math.Min(1.0, Data.Opacity + (e.Delta > 0 ? 0.05 : -0.05)));
                _opacitySlider.Value = next;
            }
        }

        private void OnWindowMouseEnter(object sender, MouseEventArgs e)
        {
            if (!Data.Collapsed) UpdateHeaderVisualState(true, false);
        }

        private void OnWindowMouseLeave(object sender, MouseEventArgs e)
        {
            if (!Data.Collapsed) UpdateHeaderVisualState(false, false);
        }

        private void UpdateHeaderVisualState(bool hovered, bool instant)
        {
            bool showChrome = hovered || _isAppearanceOpen || _isConfirmOpen;
            double targetChrome = showChrome ? 1.0 : 0.0;
            double targetFooter = showChrome ? 1.0 : 0.0;
            double targetPinDot = (!showChrome && Data.Topmost) ? 0.55 : 0.0;

            if (instant)
            {
                _headerChrome.Opacity = targetChrome;
                _footerGrid.Opacity = targetFooter;
                _pinnedIdleDot.Opacity = targetPinDot;
            }
            else
            {
                int ms = showChrome ? 140 : 230;
                AnimateOpacity(_headerChrome, targetChrome, ms);
                AnimateOpacity(_footerGrid, targetFooter, ms);
                AnimateOpacity(_pinnedIdleDot, targetPinDot, ms);
            }
        }

        private void UpdateElevation(bool active)
        {
            if (_shadowEffect == null || _theme == null) return;
            _shadowEffect.BlurRadius = active ? 26 : 20;
            _shadowEffect.ShadowDepth = active ? 7 : 5;
            _shadowEffect.Opacity = active ? Math.Min(0.45, _theme.ShadowOpacity + 0.05) : _theme.ShadowOpacity;
        }

        private void UpdateAllCounts()
        {
            int grandTotal = 0;
            int grandDone = 0;

            for (int i = 0; i < Data.Sections.Count && i < _sectionCountLabels.Count; i++)
            {
                int secTotal = 0;
                int secDone = 0;
                List<ChecklistItemData> items = Data.Sections[i].Items;
                if (items != null)
                {
                    for (int j = 0; j < items.Count; j++)
                    {
                        if (!string.IsNullOrWhiteSpace(items[j].Text))
                        {
                            secTotal++;
                            if (items[j].Done) secDone++;
                        }
                    }
                }
                grandTotal += secTotal;
                grandDone += secDone;
                _sectionCountLabels[i].Text = secTotal == 0 ? string.Empty : (secDone + "/" + secTotal);
            }

            _statusText.Text = grandTotal == 0 ? "分格待办 · 拖动分隔条可调比例" : ("总进度 " + grandDone + "/" + grandTotal);
            int pending = grandTotal - grandDone;
            _tailCountText.Text = pending > 0 ? pending.ToString() : string.Empty;
            _tailCountText.Visibility = pending > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void NotifyChanged()
        {
            Data.UpdatedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            if (Changed != null) Changed(this);
        }

        private static void AnimateOpacity(UIElement target, double to, int durationMs)
        {
            DoubleAnimation anim = new DoubleAnimation(to, new Duration(TimeSpan.FromMilliseconds(durationMs)));
            anim.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut };
            target.BeginAnimation(UIElement.OpacityProperty, anim);
        }

        private static ControlTemplate BuildRoundedButtonTemplate(double radius)
        {
            string xaml =
                "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Button'>" +
                "  <Border x:Name='bd' Background='{TemplateBinding Background}' CornerRadius='" + radius + "' Padding='{TemplateBinding Padding}' SnapsToDevicePixels='True'>" +
                "    <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>" +
                "  </Border>" +
                "  <ControlTemplate.Triggers>" +
                "    <Trigger Property='IsMouseOver' Value='True'>" +
                "      <Setter TargetName='bd' Property='Background' Value='{DynamicResource BtnHoverBg}'/>" +
                "    </Trigger>" +
                "    <Trigger Property='IsPressed' Value='True'>" +
                "      <Setter TargetName='bd' Property='Opacity' Value='0.72'/>" +
                "    </Trigger>" +
                "  </ControlTemplate.Triggers>" +
                "</ControlTemplate>";
            return (ControlTemplate)XamlReader.Parse(xaml);
        }

        private static ControlTemplate BuildPlainButtonTemplate()
        {
            string xaml =
                "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Button'>" +
                "  <Border Background='Transparent' HorizontalAlignment='Stretch' VerticalAlignment='Stretch'>" +
                "    <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>" +
                "  </Border>" +
                "</ControlTemplate>";
            return (ControlTemplate)XamlReader.Parse(xaml);
        }

        private static Style BuildThinScrollViewerStyle()
        {
            string xaml =
                "<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='ScrollViewer'>" +
                "  <Setter Property='Template'>" +
                "    <Setter.Value>" +
                "      <ControlTemplate TargetType='ScrollViewer'>" +
                "        <Grid>" +
                "          <ScrollContentPresenter x:Name='PART_ScrollContentPresenter' Margin='{TemplateBinding Padding}' CanContentScroll='{TemplateBinding CanContentScroll}'/>" +
                "          <ScrollBar x:Name='PART_VerticalScrollBar' HorizontalAlignment='Right' Width='5' Margin='0,2,2,2'" +
                "                     Value='{TemplateBinding VerticalOffset}' Maximum='{TemplateBinding ScrollableHeight}'" +
                "                     ViewportSize='{TemplateBinding ViewportHeight}' Visibility='{TemplateBinding ComputedVerticalScrollBarVisibility}'>" +
                "            <ScrollBar.Template>" +
                "              <ControlTemplate TargetType='ScrollBar'>" +
                "                <Grid Background='Transparent'>" +
                "                  <Track x:Name='PART_Track' IsDirectionReversed='True'>" +
                "                    <Track.Thumb>" +
                "                      <Thumb>" +
                "                        <Thumb.Template>" +
                "                          <ControlTemplate TargetType='Thumb'>" +
                "                            <Border x:Name='thumbBd' Background='{DynamicResource ScrollThumbBg}' CornerRadius='2.5' Margin='0.5,0,0.5,0'/>" +
                "                            <ControlTemplate.Triggers>" +
                "                              <Trigger Property='IsMouseOver' Value='True'>" +
                "                                <Setter TargetName='thumbBd' Property='Background' Value='{DynamicResource ScrollThumbHoverBg}'/>" +
                "                              </Trigger>" +
                "                            </ControlTemplate.Triggers>" +
                "                          </ControlTemplate>" +
                "                        </Thumb.Template>" +
                "                      </Thumb>" +
                "                    </Track.Thumb>" +
                "                  </Track>" +
                "                </Grid>" +
                "              </ControlTemplate>" +
                "            </ScrollBar.Template>" +
                "          </ScrollBar>" +
                "        </Grid>" +
                "      </ControlTemplate>" +
                "    </Setter.Value>" +
                "  </Setter>" +
                "</Style>";
            return (Style)XamlReader.Parse(xaml);
        }

        private static Style BuildMinimalSliderStyle()
        {
            string xaml =
                "<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Slider'>" +
                "  <Setter Property='FocusVisualStyle' Value='{x:Null}'/>" +
                "  <Setter Property='Template'>" +
                "    <Setter.Value>" +
                "      <ControlTemplate TargetType='Slider'>" +
                "        <Grid VerticalAlignment='Center' Height='18'>" +
                "          <Border Height='3' CornerRadius='1.5' Background='{DynamicResource SliderTrackBg}' VerticalAlignment='Center'/>" +
                "          <Track x:Name='PART_Track'>" +
                "            <Track.DecreaseRepeatButton>" +
                "              <RepeatButton Command='Slider.DecreaseLarge' Opacity='0'/>" +
                "            </Track.DecreaseRepeatButton>" +
                "            <Track.IncreaseRepeatButton>" +
                "              <RepeatButton Command='Slider.IncreaseLarge' Opacity='0'/>" +
                "            </Track.IncreaseRepeatButton>" +
                "            <Track.Thumb>" +
                "              <Thumb Width='12' Height='12' Cursor='Hand'>" +
                "                <Thumb.Template>" +
                "                  <ControlTemplate TargetType='Thumb'>" +
                "                    <Ellipse Fill='{DynamicResource SliderThumbBg}' Stroke='#30FFFFFF' StrokeThickness='1'/>" +
                "                  </ControlTemplate>" +
                "                </Thumb.Template>" +
                "              </Thumb>" +
                "            </Track.Thumb>" +
                "          </Track>" +
                "        </Grid>" +
                "      </ControlTemplate>" +
                "    </Setter.Value>" +
                "  </Setter>" +
                "</Style>";
            return (Style)XamlReader.Parse(xaml);
        }

        private static Style BuildMinimalSplitterStyle()
        {
            string xaml =
                "<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='GridSplitter'>" +
                "  <Setter Property='FocusVisualStyle' Value='{x:Null}'/>" +
                "  <Setter Property='Template'>" +
                "    <Setter.Value>" +
                "      <ControlTemplate TargetType='GridSplitter'>" +
                "        <Grid Background='#01000000'>" +
                "          <Border x:Name='pill' Width='28' Height='2.5' CornerRadius='1.25' Background='{DynamicResource SplitterPillBg}' Opacity='0' HorizontalAlignment='Center' VerticalAlignment='Center'/>" +
                "        </Grid>" +
                "        <ControlTemplate.Triggers>" +
                "          <Trigger Property='IsMouseOver' Value='True'>" +
                "            <Setter TargetName='pill' Property='Opacity' Value='0.85'/>" +
                "          </Trigger>" +
                "          <Trigger Property='IsDragging' Value='True'>" +
                "            <Setter TargetName='pill' Property='Opacity' Value='1.0'/>" +
                "          </Trigger>" +
                "        </ControlTemplate.Triggers>" +
                "      </ControlTemplate>" +
                "    </Setter.Value>" +
                "  </Setter>" +
                "</Style>";
            return (Style)XamlReader.Parse(xaml);
        }
    }
}
