using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace CertidaoInteiroTeor.App.Converters;

/// <summary>true → Collapsed, false → Visible.</summary>
public sealed class InverterVisibilidade : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is true ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Número &gt; 0 → Visible.</summary>
public sealed class MaiorQueZeroParaVisibilidade : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is int n && n > 0 ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>null → Collapsed.</summary>
public sealed class NuloParaOculto : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is null ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>null → Visible (ex.: mostra "carregando" enquanto a imagem não chega).</summary>
public sealed class NuloParaVisivel : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is null ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Número &gt; 0 → true.</summary>
public sealed class MaiorQueZeroParaBool : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value is int n && n > 0;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Cor da etiqueta do leitor: verde = neste computador, laranja = ChatGPT (online).</summary>
public sealed class CorMotor : IValueConverter
{
    private static readonly System.Windows.Media.Brush Local = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x2E, 0x7D, 0x32));
    private static readonly System.Windows.Media.Brush Online = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xB2, 0x6A, 0x00));

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value is true ? Online : Local;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
