using System;
using System.Collections.Generic;
using System.Configuration;
using System.Data;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using NovaniX_TOC.Services;
using NovaniX_TOC.ViewModels;
using NovaniX_TOC.Views;

namespace NovaniX_TOC
{
    public partial class App : Application
    {
        private SieversM9ModbusService _modbusService;
        private SieversM9ViewModel _viewModel;
        private bool _isCleaningUp;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            _modbusService = new SieversM9ModbusService();
            _viewModel = new SieversM9ViewModel(_modbusService);

            var controlView = new SieversM9ControlView
            {
                DataContext = _viewModel
            };

            var hostWindow = new Window
            {
                Title = "NovaniX_TOC - Sievers M9/M9e Monitor",
                Width = 1120,
                Height = 760,
                Background = System.Windows.Media.Brushes.Transparent,
                Content = controlView
            };

            hostWindow.Closing += OnHostWindowClosing;
            hostWindow.Closed += OnHostWindowClosed;

            MainWindow = hostWindow;
            hostWindow.Show();
        }

        private async void OnHostWindowClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (_isCleaningUp || _modbusService == null) return;

            e.Cancel = true;
            _isCleaningUp = true;

            try
            {
                await _modbusService.DisconnectAsync().ConfigureAwait(true);
            }
            catch
            {
            }
            finally
            {
                if (sender is Window win)
                {
                    win.Closing -= OnHostWindowClosing;
                    win.Close();
                }
            }
        }

        private void OnHostWindowClosed(object sender, EventArgs e)
        {
            if (sender is Window win)
            {
                win.Closing -= OnHostWindowClosing;
                win.Closed -= OnHostWindowClosed;
            }

            if (_viewModel is IDisposable disposableVm)
            {
                disposableVm.Dispose();
                _viewModel = null;
            }

            if (_modbusService != null)
            {
                _modbusService.Dispose();
                _modbusService = null;
            }
        }
    }
}