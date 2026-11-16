using System.Windows;
using System.Windows.Controls;
using PostOffice.ViewModels;

namespace PostOffice.Views;

// Представление паттерна MVVM: окно показывает данные и вызывает команды модели представления
public partial class MainWindow : Window
{

    // модель представления, к которой привязано окно
    private readonly MainWindowViewModel _mainWindowViewModel;


    public MainWindow() {
        InitializeComponent();

        // связь представления с моделью представления
        _mainWindowViewModel = new MainWindowViewModel();
        DataContext = _mainWindowViewModel;
    } // MainWindow


    // Добавленный клиент или издание могут оказаться за пределами видимых строк.
    private void Dgr_SelectionChanged(object sender, SelectionChangedEventArgs e) {
        var grid = (DataGrid)sender;
        if (grid.SelectedItem != null) {
            grid.ScrollIntoView(grid.SelectedItem);
        } // if
    } // Dgr_SelectionChanged

} // class MainWindow
