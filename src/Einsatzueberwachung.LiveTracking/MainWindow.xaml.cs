using System.Windows;

namespace Einsatzueberwachung.LiveTracking
{
    public partial class MainWindow : Window
    {
        private bool _isClosing;

        public MainWindow()
        {
            InitializeComponent();

            if (DataContext is MainViewModel viewModel)
            {
                viewModel.LoadSettings();
            }
        }

        private async void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (_isClosing)
                return;

            e.Cancel = true;
            _isClosing = true;
            IsEnabled = false;

            try
            {
                if (DataContext is MainViewModel viewModel)
                    await viewModel.DisposeAsync();
            }
            finally
            {
                _ = Dispatcher.BeginInvoke(new Action(Close));
            }
        }
    }
}
