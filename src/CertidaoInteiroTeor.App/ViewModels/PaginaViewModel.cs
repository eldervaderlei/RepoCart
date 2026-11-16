using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Media.Imaging;
using CertidaoInteiroTeor.Core.Models;

namespace CertidaoInteiroTeor.App.ViewModels;

/// <summary>Área marcada pelo escrevente na foto. A 1ª é o termo; as demais, averbações.</summary>
public sealed class AreaSelecionada(Retangulo pixels) : ObservableObject
{
    private string _rotulo = string.Empty;
    public Retangulo Pixels { get; } = pixels;
    public string Rotulo { get => _rotulo; set => Set(ref _rotulo, value); }
}

/// <summary>Uma foto carregada (somente em memória).</summary>
public sealed class PaginaViewModel : ObservableObject
{
    private PreparedImage _imagem;
    private BitmapImage _bitmap;
    private BitmapImage _miniatura;
    private int _ordem;
    private string _avisoQualidade = string.Empty;

    public PaginaViewModel(PreparedImage imagem)
    {
        _imagem = imagem;
        Original = imagem;
        _bitmap = CriarBitmap(imagem.Jpeg, null);
        _miniatura = CriarBitmap(imagem.Jpeg, 200);
        Areas.CollectionChanged += (_, _) =>
        {
            for (var i = 0; i < Areas.Count; i++) Areas[i].Rotulo = i == 0 ? "Termo" : $"Averbação {i}";
            OnPropertyChanged(nameof(ResumoAreas));
        };
    }

    public PreparedImage Imagem
    {
        get => _imagem;
        set
        {
            if (!Set(ref _imagem, value)) return;
            Areas.Clear(); // a foto mudou (girou): as áreas antigas não valem mais
            Bitmap = CriarBitmap(value.Jpeg, null);
            Miniatura = CriarBitmap(value.Jpeg, 200);
            OnPropertyChanged(nameof(Modificada));
        }
    }

    /// <summary>A foto como foi aberta (para "Voltar à foto original").</summary>
    public PreparedImage Original { get; }

    /// <summary>Foi girada, cortada ou melhorada.</summary>
    public bool Modificada => !ReferenceEquals(_imagem, Original);

    /// <summary>Problema de qualidade encontrado ao abrir (tremida, escura, pouca resolução); vazio = foto boa.</summary>
    public string AvisoQualidade
    {
        get => _avisoQualidade;
        set { if (Set(ref _avisoQualidade, value)) OnPropertyChanged(nameof(TemAvisoQualidade)); }
    }

    public bool TemAvisoQualidade => _avisoQualidade.Length > 0;

    public ObservableCollection<AreaSelecionada> Areas { get; } = [];

    public BitmapImage Bitmap { get => _bitmap; private set => Set(ref _bitmap, value); }
    public BitmapImage Miniatura { get => _miniatura; private set => Set(ref _miniatura, value); }
    public string Nome => _imagem.NomeOriginal;
    public int Ordem { get => _ordem; set => Set(ref _ordem, value); }

    public string ResumoAreas => Areas.Count switch
    {
        0 => "Página inteira",
        1 => "Área do termo marcada",
        _ => $"Termo + {Areas.Count - 1} averbação(ões)",
    };

    private static BitmapImage CriarBitmap(byte[] jpeg, int? larguraDecodificada)
    {
        var bmp = new BitmapImage();
        using (var ms = new MemoryStream(jpeg, writable: false))
        {
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;   // copia para a memória; não usa cache em disco
            if (larguraDecodificada is { } w) bmp.DecodePixelWidth = w;
            bmp.StreamSource = ms;
            bmp.EndInit();
        }
        bmp.Freeze();
        return bmp;
    }
}
