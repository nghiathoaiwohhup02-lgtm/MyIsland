using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Windows.Media;

namespace MyIsland;

/// <summary>Một ứng dụng được ghim, lưu trong dock.json.</summary>
public sealed record DockPin(AppIdentity App, string Name, string Arguments = "");

/// <summary>Một biểu tượng trên dock.</summary>
public sealed class DockItem(AppIdentity app, string name) : INotifyPropertyChanged
{
    private IReadOnlyList<AppWindow> _windows = [];
    private bool _isActive;

    public event PropertyChangedEventHandler? PropertyChanged;

    public AppIdentity App { get; } = app;
    public string Name { get; } = name;
    public ImageSource? Icon { get; } = app.LoadIcon();
    public string Arguments { get; init; } = "";
    public bool IsPinned { get; set; }
    public bool IsRunning => _windows.Count > 0;

    public IReadOnlyList<AppWindow> Windows
    {
        get => _windows;
        set
        {
            bool wasRunning = IsRunning;
            _windows = value;
            if (wasRunning != IsRunning) PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsRunning)));
        }
    }

    public bool IsActive
    {
        get => _isActive;
        set
        {
            if (_isActive == value) return;
            _isActive = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsActive)));
        }
    }
}

/// <summary>Danh sách trên dock: các app ghim, rồi tới app đang chạy chưa ghim.</summary>
public sealed class DockItems
{
    private const string FileName = "dock";
    private readonly List<DockPin> _pins;

    public DockItems()
    {
        _pins = Storage.Load<List<DockPin>>(FileName);
        if (_pins.Count == 0) _pins = ReadTaskbarPins();
        foreach (DockPin pin in _pins)
            Items.Add(new DockItem(pin.App, pin.Name) { IsPinned = true, Arguments = pin.Arguments });
    }

    public ObservableCollection<DockItem> Items { get; } = [];

    public void Refresh(IntPtr foreground)
    {
        var running = AppWindows.GetAll().GroupBy(w => w.App).ToDictionary(g => g.Key, g => (IReadOnlyList<AppWindow>)[.. g]);
        for (int i = Items.Count - 1; i >= 0; i--)
        {
            DockItem item = Items[i];
            // Lối tắt có tham số (như web app của Chrome) không phân biệt được với chính Chrome.
            item.Windows = item.Arguments.Length == 0 && running.Remove(item.App, out var windows) ? windows : [];
            item.IsActive = item.Windows.Any(w => w.Handle == foreground);
            if (!item.IsPinned && !item.IsRunning) Items.RemoveAt(i);
        }
        foreach (var (app, windows) in running)
            Items.Add(new DockItem(app, app.LoadName()) { Windows = windows, IsActive = windows.Any(w => w.Handle == foreground) });
    }

    public void SetPinned(DockItem item, bool pinned)
    {
        item.IsPinned = pinned;
        int target = Items.Count(i => i.IsPinned && i != item);
        Items.Move(Items.IndexOf(item), target);
        if (!pinned && !item.IsRunning) Items.Remove(item);
        Save();
    }

    /// <summary>Kéo <paramref name="item"/> tới chỗ của <paramref name="target"/>; kéo vào vùng ghim thì được ghim.</summary>
    public void Move(DockItem item, DockItem target)
    {
        if (item == target) return;
        if (target.IsPinned) item.IsPinned = true;
        Items.Move(Items.IndexOf(item), Items.IndexOf(target));
        Save();
    }

    private void Save() =>
        Storage.TrySave(FileName, Items.Where(i => i.IsPinned).Select(i => new DockPin(i.App, i.Name, i.Arguments)).ToList());

    // Lần đầu bật dock: lấy các app đang ghim trên taskbar (chỉ đọc, không sửa gì ở đó).
    private static List<DockPin> ReadTaskbarPins()
    {
        var pins = new List<DockPin>();
        string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar");
        string explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
        try
        {
            if (Directory.Exists(folder))
            {
                dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", throwOnError: true)!)!;
                foreach (string file in Directory.GetFiles(folder, "*.lnk"))
                {
                    dynamic link = shell.CreateShortcut(file);
                    string target = (string)link.TargetPath;
                    if (File.Exists(target))
                        pins.Add(new DockPin(new AppIdentity(target, false), Path.GetFileNameWithoutExtension(file), (string)link.Arguments));
                }
            }
        }
        catch (Exception ex)
        {
            Storage.Log(ex);
        }
        if (!pins.Any(p => p.App.Target.Equals(explorer, StringComparison.OrdinalIgnoreCase)))
            pins.Insert(0, new DockPin(new AppIdentity(explorer, false), "File Explorer"));
        return pins;
    }
}
