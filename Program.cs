using System.Diagnostics;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using HidSharp;
using Microsoft.Win32;
using Nefarius.ViGEm.Client;
using Nefarius.ViGEm.Client.Targets.Xbox360;

namespace DS4Launcher;

public record Game(string Name, string Path, string? Emulator);

public static class Program
{
    [STAThread]
    public static void Main() => new Application().Run(new MainWindow());
}

public class MainWindow : Window
{
    const int Step = 236;
    static readonly string Dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DS4Launcher");
    static readonly string Store = System.IO.Path.Combine(Dir, "games.json");

    readonly List<Game> games = new();
    readonly StackPanel tiles = new() { Orientation = Orientation.Horizontal };
    readonly ScrollViewer scroller = new()
    {
        HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
        VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
        VerticalAlignment = VerticalAlignment.Center
    };
    readonly TextBlock title = Label(40);
    readonly TextBlock hint = Label(18);
    readonly TextBlock clock = Label(24);
    readonly Bridge bridge = new();
    int sel;

    static TextBlock Label(double size) => new()
    {
        FontSize = size,
        Foreground = Brushes.White,
        FontFamily = new FontFamily("Segoe UI Light")
    };

    public MainWindow()
    {
        Title = "Clean Launcher";
        WindowState = WindowState.Maximized;
        WindowStyle = WindowStyle.None;
        Background = new LinearGradientBrush(Color.FromRgb(10, 31, 68), Color.FromRgb(30, 136, 229), 45);

        scroller.Content = tiles;
        title.HorizontalAlignment = HorizontalAlignment.Center;
        title.Margin = new Thickness(0, 0, 0, 10);
        hint.HorizontalAlignment = HorizontalAlignment.Center;
        hint.Opacity = 0.7;
        clock.HorizontalAlignment = HorizontalAlignment.Right;

        var grid = new Grid { Margin = new Thickness(60, 30, 60, 30) };
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition());
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetRow(scroller, 1);
        var bottom = new StackPanel();
        bottom.Children.Add(title);
        bottom.Children.Add(hint);
        Grid.SetRow(bottom, 2);
        grid.Children.Add(clock);
        grid.Children.Add(scroller);
        grid.Children.Add(bottom);
        Content = grid;

        LoadGames();
        KeyDown += OnKey;
        Loaded += (_, _) => Build();

        bridge.Left += () => Dispatcher.Invoke(() => Move(-1));
        bridge.Right += () => Dispatcher.Invoke(() => Move(1));
        bridge.Select += () => Dispatcher.Invoke(ActivateSelected);
        bridge.Start();

        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += (_, _) =>
        {
            clock.Text = DateTime.Now.ToString("HH:mm");
            hint.Text = bridge.Status + "   |   Enter: open   Delete: remove   Esc: exit";
        };
        timer.Start();
    }

    void OnKey(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Left: Move(-1); break;
            case Key.Right: Move(1); break;
            case Key.Enter: ActivateSelected(); break;
            case Key.Delete: Remove(); break;
            case Key.Escape: Close(); break;
        }
    }

    void Move(int d)
    {
        sel = Math.Clamp(sel + d, 0, games.Count);
        Build();
    }

    void ActivateSelected()
    {
        if (sel == games.Count) AddGame();
        else Launch(games[sel]);
    }

    void Remove()
    {
        if (sel >= games.Count) return;
        games.RemoveAt(sel);
        sel = Math.Min(sel, games.Count);
        SaveGames();
        Build();
    }

    void AddGame()
    {
        var d = new OpenFileDialog { Title = "Pick a game or a ROM" };
        if (d.ShowDialog() != true) return;
        string? emu = null;
        var ext = System.IO.Path.GetExtension(d.FileName).ToLower();
        if (ext is not (".exe" or ".lnk" or ".bat" or ".url"))
        {
            var e = new OpenFileDialog { Title = "Pick the emulator for this file", Filter = "Programs|*.exe" };
            if (e.ShowDialog() != true) return;
            emu = e.FileName;
        }
        games.Add(new Game(System.IO.Path.GetFileNameWithoutExtension(d.FileName), d.FileName, emu));
        sel = games.Count - 1;
        SaveGames();
        Build();
    }

    void Launch(Game g)
    {
        try
        {
            var file = g.Emulator ?? g.Path;
            Process.Start(new ProcessStartInfo
            {
                FileName = file,
                Arguments = g.Emulator != null ? $"{(char)34}{g.Path}{(char)34}" : "",
                WorkingDirectory = System.IO.Path.GetDirectoryName(file) ?? "",
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Could not start");
        }
    }

    void LoadGames()
    {
        try
        {
            if (System.IO.File.Exists(Store))
                games.AddRange(JsonSerializer.Deserialize<List<Game>>(System.IO.File.ReadAllText(Store)) ?? new());
        }
        catch { }
    }

    void SaveGames()
    {
        System.IO.Directory.CreateDirectory(Dir);
        System.IO.File.WriteAllText(Store, JsonSerializer.Serialize(games));
    }

    static ImageSource? GetIcon(string path)
    {
        try
        {
            using var ic = System.Drawing.Icon.ExtractAssociatedIcon(path);
            if (ic == null) return null;
            return System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(ic.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
        }
        catch { return null; }
    }

    static TextBlock Big(string s) => new()
    {
        Text = s,
        FontSize = 80,
        Foreground = Brushes.White,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center
    };

    void Build()
    {
        tiles.Children.Clear();
        for (int i = 0; i <= games.Count; i++)
        {
            bool on = i == sel;
            var g = i < games.Count ? games[i] : null;
            var b = new Border
            {
                Width = 200,
                Height = 200,
                Margin = new Thickness(18),
                CornerRadius = new CornerRadius(8),
                Background = new SolidColorBrush(Color.FromArgb((byte)(on ? 0x99 : 0x55), 10, 31, 68)),
                BorderBrush = on ? Brushes.White : Brushes.Transparent,
                BorderThickness = new Thickness(3),
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = new ScaleTransform(on ? 1.15 : 1, on ? 1.15 : 1)
            };
            if (g == null) b.Child = Big("+");
            else
            {
                var icon = GetIcon(g.Path);
                b.Child = icon != null
                    ? new Image { Source = icon, Width = 96, Height = 96 }
                    : Big(g.Name.Substring(0, 1).ToUpper());
            }
            tiles.Children.Add(b);
        }
        title.Text = sel < games.Count ? games[sel].Name : "Add a game";
        scroller.ScrollToHorizontalOffset(Math.Max(0, sel * Step + Step / 2 - scroller.ActualWidth / 2));
    }
}

public class Bridge
{
    public event Action? Left, Right, Select;
    public string Status { get; private set; } = "Starting...";

    public void Start() => new Thread(Run) { IsBackground = true }.Start();

    static short Ax(byte v) => (short)Math.Clamp((v - 128) * 257, -32768, 32767);
    static short AxY(byte v) => (short)Math.Clamp(-(v - 128) * 257, -32768, 32767);

    void Run()
    {
        try
        {
            using var client = new ViGEmClient();
            var pad = client.CreateXbox360Controller();
            pad.Connect();
            bool pl = false, pr = false, pc = false;

            while (true)
            {
                var dev = DeviceList.Local.GetHidDevices(0x054C)
                    .FirstOrDefault(d => d.ProductID == 0x05C4 || d.ProductID == 0x09CC);
                if (dev == null) { Status = "Connect a DS4 controller"; Thread.Sleep(2000); continue; }

                try
                {
                    using var s = dev.Open();
                    var buf = new byte[dev.GetMaxInputReportLength()];
                    Status = "DS4 connected as an Xbox 360 pad";

                    while (true)
                    {
                        s.Read(buf);
                        int o = buf[0] == 0x01 ? 1 : buf[0] == 0x11 ? 3 : -1;
                        if (o < 0) continue;

                        pad.SetAxisValue(Xbox360Axis.LeftThumbX, Ax(buf[o]));
                        pad.SetAxisValue(Xbox360Axis.LeftThumbY, AxY(buf[o + 1]));
                        pad.SetAxisValue(Xbox360Axis.RightThumbX, Ax(buf[o + 2]));
                        pad.SetAxisValue(Xbox360Axis.RightThumbY, AxY(buf[o + 3]));

                        byte b1 = buf[o + 4], b2 = buf[o + 5], b3 = buf[o + 6];
                        int hat = b1 & 0x0F;

                        pad.SetButtonState(Xbox360Button.X, (b1 & 0x10) != 0);
                        pad.SetButtonState(Xbox360Button.A, (b1 & 0x20) != 0);
                        pad.SetButtonState(Xbox360Button.B, (b1 & 0x40) != 0);
                        pad.SetButtonState(Xbox360Button.Y, (b1 & 0x80) != 0);

                        pad.SetButtonState(Xbox360Button.Up, hat == 7 || hat == 0 || hat == 1);
                        pad.SetButtonState(Xbox360Button.Right, hat >= 1 && hat <= 3);
                        pad.SetButtonState(Xbox360Button.Down, hat >= 3 && hat <= 5);
                        pad.SetButtonState(Xbox360Button.Left, hat >= 5 && hat <= 7);

                        pad.SetButtonState(Xbox360Button.LeftShoulder, (b2 & 0x01) != 0);
                        pad.SetButtonState(Xbox360Button.RightShoulder, (b2 & 0x02) != 0);
                        pad.SetButtonState(Xbox360Button.Back, (b2 & 0x10) != 0);
                        pad.SetButtonState(Xbox360Button.Start, (b2 & 0x20) != 0);
                        pad.SetButtonState(Xbox360Button.LeftThumb, (b2 & 0x40) != 0);
                        pad.SetButtonState(Xbox360Button.RightThumb, (b2 & 0x80) != 0);
                        pad.SetButtonState(Xbox360Button.Guide, (b3 & 0x01) != 0);

                        pad.SetSliderValue(Xbox360Slider.LeftTrigger, buf[o + 7]);
                        pad.SetSliderValue(Xbox360Slider.RightTrigger, buf[o + 8]);

                        bool l = (hat >= 5 && hat <= 7) || buf[o] < 60;
                        bool r = (hat >= 1 && hat <= 3) || buf[o] > 195;
                        bool c = (b1 & 0x20) != 0;
                        if (l && !pl) Left?.Invoke();
                        if (r && !pr) Right?.Invoke();
                        if (c && !pc) Select?.Invoke();
                        pl = l; pr = r; pc = c;
                    }
                }
                catch
                {
                    Status = "Controller lost, retrying";
                    Thread.Sleep(1000);
                }
            }
        }
        catch
        {
            Status = "ViGEmBus driver problem";
        }
    }
}
