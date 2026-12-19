using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace Shike;

internal sealed partial class PlannerWindow : PlannerSurface
{
    internal enum View { Today, Agenda, Pending, Completed, Calendar, Form }

    private readonly Journal book;
    private readonly ScheduleHistory history = new();
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly Func<DateTime> clock;
    private readonly Border content = new(), chat = new(), top = new(), bottom = new();
    private readonly GridSplitter splitter = new()
    {
        ResizeDirection = GridResizeDirection.Rows, ResizeBehavior = GridResizeBehavior.PreviousAndNext,
        HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch,
        KeyboardIncrement = 12, Cursor = new Cursor(StandardCursorType.SizeNorthSouth)
    };
    private readonly Grid frame;
    private TextBlock timestamp, feedback;
    private Action<DateTime> updateToday;
    private DateTime lastDay, statusUntil;
    private View page, lastList;
    private bool compact;
    private double expandedHeight;
    private readonly Dictionary<string, Window> alarms = new();
    private readonly string showFile = Path.Combine(StoragePaths.Root, "show.request");

    internal PlannerWindow(Journal journal, Func<DateTime> localTime = null)
    {
        book = journal;
        clock = localTime ?? (() => DateTime.Now);
        lastDay = clock().Date;
        book.EnsureSeries(lastDay, Scheduler.ReminderDays, clock());
        Palette(book);
        LoadConnection();
        history.Applied += changed =>
        {
            foreach (var id in changed)
                if (alarms.TryGetValue(id, out var alarm)) alarm.Close();
        };
        Title = "拾刻 · 桌面日程";
        SystemDecorations = SystemDecorations.None;
        CanResize = true;
        MinWidth = 388;
        MinHeight = 530;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        book.WindowSizes.TryGetValue("linux", out var saved);
        Width = Math.Clamp(saved?.Width ?? 452, MinWidth, 3000);
        Height = Math.Clamp(saved?.Height ?? 748, MinHeight, 2000);
        var icon = Path.Combine(AppContext.BaseDirectory, "shike.png");
        if (File.Exists(icon))
            Icon = new WindowIcon(icon);
        frame = Vertical("Auto,*,Auto,0,0", top, content, bottom, splitter, chat);
        frame.Margin = new Thickness(14, 9, 14, 10);
        Content = new Border { Child = frame, Background = Paper, BorderBrush = Edge, BorderThickness = new Thickness(1) };
        splitter.DragCompleted += (_, _) => book.ChatHeight = frame.RowDefinitions[4].ActualHeight;
        splitter.KeyUp += (_, _) => book.ChatHeight = frame.RowDefinitions[4].ActualHeight;
        splitter.DoubleTapped += (_, _) => { book.ChatHeight = 0; LayoutChat(); };
        frame.SizeChanged += (_, _) => LayoutChat();
        AddHandler(PointerPressedEvent, ResizeAtEdge, RoutingStrategies.Tunnel);
        AddHandler(KeyDownEvent, Shortcut, RoutingStrategies.Tunnel);
        EnableDrop();
        Opened += (_, _) =>
        {
            var screen = Screens.ScreenFromWindow(this) ?? Screens.Primary;
            if (screen != null)
            {
                Width = Math.Min(Width, screen.WorkingArea.Width / screen.Scaling - 10);
                Height = Math.Min(Height, screen.WorkingArea.Height / screen.Scaling - 10);
            }
            if (book.X > -100000 && book.Y > -100000 && Screens.All.Any(s =>
                s.WorkingArea.Contains(new PixelPoint((int)book.X + 40, (int)book.Y + 15))))
                Position = new PixelPoint((int)book.X, (int)book.Y);
            timer.Start();
        };
        timer.Tick += (_, _) => Tick();
        Closing += (_, e) =>
        {
            if (!Save() && e.CloseReason == WindowCloseReason.WindowClosing)
            {
                e.Cancel = true;
                return;
            }
            timer.Stop();
            pendingJob?.Cancel();
        };
        BuildChat();
        lastList = book.PreferToday ? View.Today : View.Agenda;
        OpenList(lastList);
        if (connectionError)
            Notify("AI 设置无法读取。请在设置中重新配置。");
    }

    private void ResizeAtEdge(object sender, PointerPressedEventArgs args)
    {
        if (compact || !args.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;
        var p = args.GetPosition(this);
        bool l = p.X <= 7, r = p.X >= Bounds.Width - 7, t = p.Y <= 7, b = p.Y >= Bounds.Height - 7;
        if (!l && !r && !t && !b)
            return;
        var edge = t ? l ? WindowEdge.NorthWest : r ? WindowEdge.NorthEast : WindowEdge.North
            : b ? l ? WindowEdge.SouthWest : r ? WindowEdge.SouthEast : WindowEdge.South
            : l ? WindowEdge.West : WindowEdge.East;
        BeginResizeDrag(edge, args);
        args.Handled = true;
    }

    private void Shortcut(object sender, KeyEventArgs args)
    {
        if (args.Key == Key.Escape && page == View.Form)
        {
            Back();
            args.Handled = true;
        }
        if (args.Key == Key.V && args.KeyModifiers == KeyModifiers.Control && importBox != null &&
            page == View.Form && args.Source == importBox)
        {
            args.Handled = true;
            _ = PasteAsync(false);
            return;
        }
        if (args.KeyModifiers != KeyModifiers.Control || page == View.Form || compact)
            return;
        if (args.Key == Key.V && (args.Source is not TextBox || args.Source == composer))
        {
            args.Handled = true;
            _ = PasteAsync(args.Source == composer);
            return;
        }
        if (args.Key == Key.Z && args.Source is not TextBox)
            Undo();
        else if (args.Key == Key.N)
            Edit();
        else
            return;
        args.Handled = true;
    }

    private bool Save()
    {
        if (WindowState == WindowState.Normal && IsVisible)
        {
            book.X = Position.X;
            book.Y = Position.Y;
            book.WindowSizes["linux"] = new SavedWindowSize { Width = Width, Height = compact ? expandedHeight : Height };
        }
        try { Vault.Save(StoragePaths.Agenda, book); return true; }
        catch
        {
            Notify("保存失败，请检查可用空间、密钥和数据目录权限。");
            return false;
        }
    }

    private bool Change(string name, Action mutate)
    {
        var change = history.Begin(book, name);
        mutate();
        return change.Commit(Save);
    }

    private void Undo()
    {
        if (history.Next == null)
            return;
        string name = history.Next;
        if (history.Undo(book, Save))
        {
            RefreshPage();
            Notify("已撤销" + name);
        }
    }

    private void Notify(string message)
    {
        if (feedback == null)
            return;
        feedback.Text = message;
        ToolTip.SetTip(feedback, message);
        statusUntil = clock().AddSeconds(8);
    }

    private void Tick()
    {
        DateTime now = clock();
        if (timestamp != null)
            timestamp.Text = now.ToString("M 月 d 日  ddd   HH:mm:ss", CultureInfo.GetCultureInfo("zh-CN"));
        if (feedback != null && now >= statusUntil)
            feedback.Text = "";
        if (File.Exists(showFile))
        {
            try { File.Delete(showFile); } catch (IOException) { }
            WindowState = WindowState.Normal;
            Activate();
        }
        if (lastDay != now.Date)
        {
            lastDay = now.Date;
            book.EnsureSeries(lastDay, Scheduler.ReminderDays, now);
            if (page != View.Form)
                RefreshPage();
        }
        updateToday?.Invoke(now);
        if (now.Second % 5 == 0 && page != View.Form)
        {
            try
            {
                int received = Inbox.Receive(StoragePaths.InboxFolder, book, Save);
                if (received > 0)
                {
                    RefreshPage();
                    Notify($"收到 {received} 项草稿，请在待确认中核对。");
                }
            }
            catch { Notify("有未能读取的导入文件，请检查 Inbox。"); }
        }
        CheckReminders(now);
    }

    private void ToggleCompact()
    {
        if (!compact)
            expandedHeight = Height;
        compact = !compact;
        MinHeight = compact ? 60 : 530;
        Height = compact ? 60 : expandedHeight;
        RefreshPage();
    }

    private void Header()
    {
        var mark = Plate(Symbol("M3 10 L8 15 17 4 M3 4 L5 6", Brushes.White, 21), Strong, 4, 10);
        var brand = Across("Auto,*", mark, Text("拾刻", 17, Ink, true));
        brand.Background = Brushes.Transparent;
        brand.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
                BeginMoveDrag(e);
        };
        var actions = Row(4);
        void IconButton(string path, string help, Action run)
        {
            var key = KeyButton("", run, plain: true, help: help);
            key.Content = Symbol(path, Muted);
            key.Width = 32;
            key.Padding = new Thickness(4);
            actions.Children.Add(key);
        }
        if (!compact)
        {
            actions.Children.Add(KeyButton(page == View.Calendar ? "返回" : "日历",
                () => { if (page == View.Calendar) OpenList(lastList); else Calendar(); }));
            var undo = KeyButton("撤销", Undo, plain: true, help: "撤销");
            undo.IsEnabled = history.Next != null;
            ToolTip.SetTip(undo, "Ctrl + Z  " + (history.Next ?? "暂无可撤销操作"));
            actions.Children.Add(undo);
            actions.Children.Add(KeyButton("设置", Settings, plain: true));
        }
        IconButton(compact ? "M3 7L10 14L17 7" : "M3 13L10 6L17 13", compact ? "展开" : "收起", ToggleCompact);
        IconButton("M2 10H18", "最小化", () => WindowState = WindowState.Minimized);
        IconButton("M4 4L16 16 M16 4L4 16", "退出拾刻", Close);
        top.Child = Across("*,Auto", brand, actions);
        top.Margin = new Thickness(0, 0, 0, compact ? 0 : 9);
        if (compact)
        {
            var next = TodayAgenda.Read(book, clock()).Current ?? book.Items.Where(p => p.Planned && !p.Done && p.At >= clock()).MinBy(p => p.At);
            ((TextBlock)brand.Children[1]).Text = next == null ? "拾刻" : $"{next.At:MM-dd HH:mm}  {next.Title}";
            ((TextBlock)brand.Children[1]).FontSize = 13;
        }
    }

    private void LayoutChat()
    {
        bool visible = !compact && page != View.Form && ShowChat;
        chat.IsVisible = splitter.IsVisible = visible;
        var area = frame.RowDefinitions[4];
        frame.RowDefinitions[1].MinHeight = visible ? 210 : 0;
        frame.RowDefinitions[3].Height = new GridLength(visible ? 14 : 0);
        area.MinHeight = visible ? 142 : 0;
        area.MaxHeight = visible ? Math.Max(142, frame.Bounds.Height - 345) : double.PositiveInfinity;
        area.Height = new GridLength(visible ? Math.Min(area.MaxHeight, book.ChatHeight >= 142 ? book.ChatHeight : 165) : 0);
    }

    private void RefreshPage()
    {
        if (page == View.Calendar)
            Calendar();
        else if (page != View.Form)
            OpenList(page);
    }

    private void Back()
    {
        if (prior == View.Calendar)
            Calendar();
        else
            OpenList(prior);
    }

    private View prior = View.Today;

    private void Form(string title, Control body, Control actions = null)
    {
        importBox = null;
        if (page != View.Form)
            prior = page;
        page = View.Form;
        updateToday = null;
        timestamp = null;
        var caption = Text(title, 17, Ink, true);
        caption.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) BeginMoveDrag(e);
        };
        top.Child = Across("Auto,*,Auto", KeyButton("返回", Back, plain: true), caption, KeyButton("关闭", Back, plain: true));
        feedback = Text("", 12, Warning, wrap: true);
        bottom.Child = Stack(6, feedback, actions);
        content.Child = Scroll(body);
        LayoutChat();
    }

    private void Display(View view, Control body)
    {
        importBox = null;
        page = view;
        Header();
        feedback = Text("", 12, Warning);
        var tools = Across("*,*,*", KeyButton("导入", ImportPage),
            KeyButton(ShowChat ? "收起对话" : "AI 对话", () =>
            {
                book.ShowAssistant = !ShowChat;
                Save();
                RefreshPage();
            }), KeyButton("＋ 添加", () => Edit(), true));
        bottom.Child = compact ? null : Stack(3, feedback, tools);
        content.Child = compact ? null : body;
        LayoutChat();
    }
}
