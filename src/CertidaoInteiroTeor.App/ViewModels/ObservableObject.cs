using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;

namespace CertidaoInteiroTeor.App.ViewModels;

public abstract class ObservableObject : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected void OnPropertyChanged([CallerMemberName] string? nome = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nome));

    protected bool Set<T>(ref T campo, T valor, [CallerMemberName] string? nome = null)
    {
        if (EqualityComparer<T>.Default.Equals(campo, valor)) return false;
        campo = valor;
        OnPropertyChanged(nome);
        return true;
    }
}

public sealed class RelayCommand(Action<object?> executar, Func<object?, bool>? podeExecutar = null) : ICommand
{
    public RelayCommand(Action executar, Func<bool>? podeExecutar = null)
        : this(_ => executar(), podeExecutar is null ? null : _ => podeExecutar()) { }

    public event EventHandler? CanExecuteChanged
    {
        add => CommandManager.RequerySuggested += value;
        remove => CommandManager.RequerySuggested -= value;
    }

    public bool CanExecute(object? parameter) => podeExecutar?.Invoke(parameter) ?? true;
    public void Execute(object? parameter) => executar(parameter);
}
