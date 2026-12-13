using System.Windows;

namespace H1R0.TV;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        var viewModel = new MainViewModel();
        DataContext = viewModel;
        Loaded += (_, _) => viewModel.Start();
        Closed += (_, _) => viewModel.Stop();
    }
}
