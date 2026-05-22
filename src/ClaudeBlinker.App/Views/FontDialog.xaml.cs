using System.Windows;
using System.Windows.Media;

namespace ClaudeBlinker.Views;

public partial class FontDialog : Window
{
    private static readonly string[] PresetFonts =
    [
        "Pretendard", "Malgun Gothic", "NanumGothic", "D2Coding",
        "Segoe UI", "Consolas", "Arial", "Tahoma"
    ];

    public string SelectedFont { get; private set; }
    public double SelectedSize { get; private set; }

    public FontDialog(string currentFont, double currentSize)
    {
        InitializeComponent();

        // 설치된 시스템 폰트 + 프리셋 병합 (중복 제거, 알파벳 정렬)
        var systemFonts = Fonts.SystemFontFamilies
            .Select(f => f.Source)
            .OrderBy(f => f)
            .ToList();

        var all = PresetFonts
            .Concat(systemFonts)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(f => f)
            .ToList();

        // 프리셋 먼저 상단에 표시
        var ordered = PresetFonts
            .Concat(all.Except(PresetFonts, StringComparer.OrdinalIgnoreCase))
            .ToList();

        FontCombo.ItemsSource = ordered;

        var match = ordered.FirstOrDefault(f =>
            string.Equals(f, currentFont, StringComparison.OrdinalIgnoreCase));
        FontCombo.SelectedItem = match ?? ordered[0];

        SizeBox.Text = currentSize.ToString("0");

        SelectedFont = currentFont;
        SelectedSize = currentSize;

        UpdatePreview();
    }

    private void UpdatePreview()
    {
        if (PreviewText == null) return;
        var family = FontCombo.SelectedItem?.ToString() ?? "Malgun Gothic";
        PreviewText.FontFamily = new System.Windows.Media.FontFamily(family);
        if (double.TryParse(SizeBox.Text, out double size) && size >= 8 && size <= 72)
            PreviewText.FontSize = size;
    }

    private void OnFontChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        => UpdatePreview();

    private void OnSizeChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
        => UpdatePreview();

    private void OnOk(object sender, RoutedEventArgs e)
    {
        SelectedFont = FontCombo.SelectedItem?.ToString() ?? "Malgun Gothic";
        if (double.TryParse(SizeBox.Text, out double size) && size >= 8 && size <= 72)
            SelectedSize = size;
        DialogResult = true;
    }

    private void OnCancel(object sender, RoutedEventArgs e)
        => DialogResult = false;
}
