using CommunityToolkit.Mvvm.ComponentModel;
using RetailERP.Models;
namespace RetailERP.ViewModels;

public partial class MainWindowViewModel : ViewModelBase
{
    [ObservableProperty] private string heading = "RetailERP";
    public Basket Cart { get; set; } = new();
}
