using System.Windows;
using System.Windows.Media;
using Scada.Core.Alarms;

namespace Scada.UI.Views;

/// <summary>Hộp xem trước khi nhập danh sách Alarm: Thêm / Sửa / Xóa / Lỗi. Còn lỗi thì không cho áp dụng.</summary>
public partial class AlarmImportWindow : Window
{
    public sealed record Line(AlarmChange Change)
    {
        public string KindText => Change.KindText;
        public string Code => Change.Code;
        public string Bit => Change.Bit;
        public string Text => Change.Text;
        public string Error => Change.Error.Length > 0 ? "  " + Change.Error : "";
        public string Guide => Change.Kind == AlarmChangeKind.Delete ? "—" : Change.Guide;
        public bool IsError => Change.Kind == AlarmChangeKind.Error;
        public Brush KindBrush => new SolidColorBrush(Change.Kind switch
        {
            AlarmChangeKind.Add => Color.FromRgb(0x4A, 0xDE, 0x80),
            AlarmChangeKind.Edit => Color.FromRgb(0x7D, 0xB3, 0xFF),
            _ => Color.FromRgb(0xF8, 0x71, 0x71),
        });
    }

    public AlarmImportWindow(AlarmImportPlan plan, string fileName)
    {
        InitializeComponent();
        int errors = plan.Count(AlarmChangeKind.Error);
        var changes = plan.Changes.Select(c => new Line(c)).ToList();
        changes.InsertRange(0, plan.FileErrors.Select(e => new Line(new AlarmChange(AlarmChangeKind.Error, "", "", "", "", e))));
        string message = plan.FileErrors.Count > 0 ? "File không đúng — kiểm tra lại file."
            : errors > 0 ? $"{errors} dòng lỗi — sửa file rồi nhập lại."
            : !plan.HasChanges ? "Không có thay đổi." : "";
        DataContext = new
        {
            FileName = fileName,
            AddCount = plan.Count(AlarmChangeKind.Add),
            EditCount = plan.Count(AlarmChangeKind.Edit),
            DeleteCount = plan.Count(AlarmChangeKind.Delete),
            ErrorCount = errors + plan.FileErrors.Count,
            plan.CanApply,
            Message = message,
            Changes = changes,
        };
    }

    private void OnApply(object sender, RoutedEventArgs e) => DialogResult = true;
}
