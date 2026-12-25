using System.IO;
using System.Windows.Controls;
using System.Windows.Threading;

namespace MyIsland;

public partial class NotesView : UserControl
{
    private readonly DispatcherTimer _saveTimer = new() { Interval = TimeSpan.FromMilliseconds(600) };
    private bool _loaded;
    private bool _dirty;

    public NotesView()
    {
        InitializeComponent();
        _saveTimer.Tick += (_, _) => Save();
        try
        {
            Editor.Text = Storage.LoadNotes();
            _loaded = true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Không đọc được thì khóa ô gõ, kẻo lưu đè mất ghi chú cũ.
            Storage.Log(ex);
            Editor.IsReadOnly = true;
            StatusText.Text = "Không đọc được ghi chú cũ, hãy khởi động lại app";
        }
    }

    public void Save()
    {
        _saveTimer.Stop();
        if (!_dirty) return;
        try
        {
            Storage.SaveNotes(Editor.Text);
            _dirty = false;
            StatusText.Text = $"Đã lưu lúc {DateTime.Now:HH:mm:ss}";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Storage.Log(ex);
            StatusText.Text = "Chưa lưu được, sẽ thử lại khi bạn gõ tiếp";
        }
    }

    private void OnTextChanged(object sender, TextChangedEventArgs e)
    {
        if (!_loaded) return;
        _dirty = true;
        StatusText.Text = "Đang gõ...";
        _saveTimer.Stop();
        _saveTimer.Start();
    }
}
