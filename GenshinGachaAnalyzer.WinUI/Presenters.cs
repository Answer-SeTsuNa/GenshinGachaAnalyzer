using System.ComponentModel;
using System.Runtime.CompilerServices;
namespace GenshinGachaAnalyzer.WinUI.Infrastructure
{
    public interface ICommand
    {
        event EventHandler? CanExecuteChanged;
        bool CanExecute(object? parameter);
        void Execute(object? parameter);
    }
    public abstract class ObservableObject : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;
        protected void Raise([CallerMemberName]string? name=null)=>PropertyChanged?.Invoke(this,new(name));
        protected bool Set<T>(ref T field,T next,[CallerMemberName]string? name=null){
            if(EqualityComparer<T>.Default.Equals(field,next))return false;
            field=next;Raise(name);return true;
        }
    }
    public sealed class RelayCommand(Action<object?> execute,Func<bool>? canExecute=null):ICommand
    {
        public event EventHandler? CanExecuteChanged{add{} remove{}}
        public bool CanExecute(object? p)=>canExecute?.Invoke()??true;
        public void Execute(object? p){if(CanExecute(p))execute(p);}
    }
}
namespace GenshinGachaAnalyzer.WinUI.ViewModels
{
    // WinUI 3 adapters for the shared managed presentation logic.
    public record SectionTab(string Name,bool IsSelected);
    public class ItemDisplayViewModel(WishItem item):Infrastructure.ObservableObject{
        public string Id=>item.Id;
        public string Name=>item.Name;
    }
    public sealed class AccountOption(string uid,bool hide){
        public string Uid=>uid;
        public bool HideUid{get;set;}=hide;
        public override string ToString()=>HideUid?"•••••••••":Uid;
    }
    public sealed class MainViewModel(WishCatalogService catalog,string? uid,Func<bool> busy,Action<Exception> error){
        public WishCatalogService Catalog=>catalog;
        public bool HideUid{get;set;}
        public bool IsBusy=>busy();
        public AccountOption? SelectedAccount=>uid==null?null:new(uid,HideUid);
        public void ReportError(Exception ex)=>error(ex);
    }
    public sealed class GoldDisplayViewModel(FiveStarEntry entry,WishCatalogService catalog,int hardPity,bool cycle):ItemDisplayViewModel(catalog.Resolve(entry.Record)){
        public FiveStarEntry Entry=>entry;
        public int? Count=>cycle?entry.UpCyclePulls??entry.ObservedUpCyclePulls:entry.Pulls??entry.ObservedPulls;
        public int Maximum=>cycle?hardPity*2:hardPity;
    }
}
