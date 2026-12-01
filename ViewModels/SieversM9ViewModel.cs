using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NovaniX_TOC.Models;
using NovaniX_TOC.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;


namespace NovaniX_TOC.ViewModels
{
    public partial class SieversM9ViewModel : ObservableObject
    {
        private readonly ISieversM9Service _service;
        private bool _suppressAutoReconnectAudit;

        private async Task OnAutoReconnectedAsync(CancellationToken ct = default)
        {
            if (_suppressAutoReconnectAudit)
            {
                return;
            }

            await _logger.LogAuditAsync(
                OperatorId,
                "AUTO_RECONNECT",
                "Sievers M9 connection restored automatically.",
                ct);
        }

        private async Task ManualReconnectAsync(CancellationToken ct = default)
        {
            if (!TryNormalizeIPv4(IpAddress, out string normalizedIp))
            {
                StatusMessage = $"Invalid IPv4 address: '{IpAddress}' (Expected format: 0.0.0.0 ~ 255.255.255.255)";
                return;
            }

            if (Port < 1 || Port > 65535)
            {
                StatusMessage = $"Invalid TCP port: {Port} (Expected range: 1 ~ 65535)";
                return;
            }

            _suppressAutoReconnectAudit = true;
            try
            {
                IpAddress = normalizedIp;
                _service.AutoReconnect = AutoReconnect;
                await _service.DisconnectAsync();
                await _service.ConnectAsync(normalizedIp, Port);
            }
            finally
            {
                _suppressAutoReconnectAudit = false;
            }
        }

        private IAsyncRelayCommand _toggleConnectionCommand;
        public IAsyncRelayCommand ToggleConnectionCommand
        {
            get { return _toggleConnectionCommand ?? (_toggleConnectionCommand = new AsyncRelayCommand(ToggleConnectionAsync)); }
        }

        private IAsyncRelayCommand _startCommand;
        public IAsyncRelayCommand StartCommand
        {
            get { return _startCommand ?? (_startCommand = new AsyncRelayCommand(StartAsync)); }
        }

        private IAsyncRelayCommand _stopCommand;
        public IAsyncRelayCommand StopCommand
        {
            get { return _stopCommand ?? (_stopCommand = new AsyncRelayCommand(StopAsync)); }
        }

        private IAsyncRelayCommand _switchToOnlineCommand;
        public IAsyncRelayCommand SwitchToOnlineCommand
        {
            get { return _switchToOnlineCommand ?? (_switchToOnlineCommand = new AsyncRelayCommand(SwitchToOnlineAsync)); }
        }

        private IAsyncRelayCommand _switchToGrabCommand;
        public IAsyncRelayCommand SwitchToGrabCommand
        {
            get { return _switchToGrabCommand ?? (_switchToGrabCommand = new AsyncRelayCommand(SwitchToGrabAsync)); }
        }

        private IAsyncRelayCommand _clearAlarmsCommand;
        public IAsyncRelayCommand ClearAlarmsCommand
        {
            get { return _clearAlarmsCommand ?? (_clearAlarmsCommand = new AsyncRelayCommand(ClearAlarmsAsync)); }
        }

        private string _ipAddress = "192.168.0.100";
        public string IpAddress
        {
            get { return _ipAddress; }
            set { SetProperty(ref _ipAddress, value); }
        }

        private int _port = 502;
        public int Port
        {
            get { return _port; }
            set { SetProperty(ref _port, value); }
        }

        private bool _isConnected;
        public bool IsConnected
        {
            get { return _isConnected; }
            set { SetProperty(ref _isConnected, value); }
        }

        private bool _autoReconnect = true;
        public bool AutoReconnect
        {
            get { return _autoReconnect; }
            set
            {
                if (SetProperty(ref _autoReconnect, value))
                {
                    if (_service != null)
                    {
                        _service.AutoReconnect = value;
                    }

                    if (!_suppressAutoReconnectAudit && _logger != null)
                    {
                        string stateText = value ? "ENABLED" : "DISABLED";
                        string details = $"AutoReconnect={stateText}, Endpoint={IpAddress}:{Port}";
                        _ = Task.Run(() => _logger.LogAuditAsync(OperatorId, "AUTO_RECONNECT_TOGGLE", details));
                    }
                }
            }
        }

        private string _statusMessage = "Disconnected";
        public string StatusMessage
        {
            get { return _statusMessage; }
            set { SetProperty(ref _statusMessage, value); }
        }

        private string _tocDisplay = "0.00 ppb";
        public string TocDisplay
        {
            get { return _tocDisplay; }
            set { SetProperty(ref _tocDisplay, value); }
        }

        private string _tcDisplay = "0.00 ppb";
        public string TcDisplay
        {
            get { return _tcDisplay; }
            set { SetProperty(ref _tcDisplay, value); }
        }

        private string _icDisplay = "0.00 ppb";
        public string IcDisplay
        {
            get { return _icDisplay; }
            set { SetProperty(ref _icDisplay, value); }
        }

        private string _currentMode = "GRAB_MODE";
        public string CurrentMode
        {
            get { return _currentMode; }
            set { SetProperty(ref _currentMode, value); }
        }

        private string _activeStream = "Vial Port";
        public string ActiveStream
        {
            get { return _activeStream; }
            set { SetProperty(ref _activeStream, value); }
        }

        private string _lastUpdated = "-";
        public string LastUpdated
        {
            get { return _lastUpdated; }
            set { SetProperty(ref _lastUpdated, value); }
        }

        private bool _hasNewData;
        public bool HasNewData
        {
            get { return _hasNewData; }
            set { SetProperty(ref _hasNewData, value); }
        }

        private bool _hasError;
        public bool HasError
        {
            get { return _hasError; }
            set { SetProperty(ref _hasError, value); }
        }

        private bool _isStandby;
        public bool IsStandby
        {
            get { return _isStandby; }
            set { SetProperty(ref _isStandby, value); }
        }

        private bool _alarm1;
        public bool Alarm1
        {
            get { return _alarm1; }
            set { SetProperty(ref _alarm1, value); }
        }

        private bool _alarm2;
        public bool Alarm2
        {
            get { return _alarm2; }
            set { SetProperty(ref _alarm2, value); }
        }

        private bool _alarm3;
        public bool Alarm3
        {
            get { return _alarm3; }
            set { SetProperty(ref _alarm3, value); }
        }

        private bool _alarm4;
        public bool Alarm4
        {
            get { return _alarm4; }
            set { SetProperty(ref _alarm4, value); }
        }

        private ushort _errorType;
        public ushort ErrorType
        {
            get { return _errorType; }
            set { SetProperty(ref _errorType, value); }
        }

        public SieversM9ViewModel(ISieversM9Service service)
        {
            _service = service ?? throw new ArgumentNullException(nameof(service));
            _service.AutoReconnect = _autoReconnect;
            _service.TelemetryUpdated += OnTelemetryUpdated;
            _service.FaultOccurred += msg =>
                Application.Current?.Dispatcher.BeginInvoke(new Action(() => StatusMessage = msg));
            _service.ReconnectOutcomeOccurred += OnReconnectOutcomeOccurred;
            InitializeSecurityBindings();
        }

        private void OnReconnectOutcomeOccurred(bool isSuccess, int attempt, string detail)
        {
            if (_suppressAutoReconnectAudit)
            {
                return;
            }

            string action = isSuccess
                ? "AUTO_RECONNECT_SUCCESS"
                : (detail != null && detail.StartsWith("EXHAUSTED:", StringComparison.OrdinalIgnoreCase)
                    ? "AUTO_RECONNECT_EXHAUSTED"
                    : "AUTO_RECONNECT_FAILED");

            string details = $"Attempt={attempt}, {detail}";
            _ = Task.Run(() => _logger.LogAuditAsync(OperatorId, action, details));
        }

        private void OnTelemetryUpdated(SieversM9Telemetry data)
        {
            Application.Current?.Dispatcher.BeginInvoke(new Action(() =>
            {
                IsConnected = data.IsConnected;
                if (!data.IsConnected)
                {
                    StatusMessage = "Disconnected";
                    return;
                }

                StatusMessage = data.HasError ? $"Error (Code: {data.ErrorType})" : "Connected";
                LastUpdated = data.Timestamp.ToString("HH:mm:ss");
                HasNewData = data.HasNewData;
                HasError = data.HasError;
                IsStandby = data.IsStandby;
                Alarm1 = data.Alarm1;
                Alarm2 = data.Alarm2;
                Alarm3 = data.Alarm3;
                Alarm4 = data.Alarm4;
                ErrorType = data.ErrorType;
                CurrentMode = data.ModeName;
                ActiveStream = SieversM9Codec.DecodeStream(data.TocStream);
                TocDisplay = $"{data.TocValue:F2} {data.TocUnit}";
                TcDisplay = $"{data.TcValue:F2} {data.TcUnit}";
                IcDisplay = $"{data.IcValue:F2} {data.IcUnit}";
            }));
        }

        private async Task ToggleConnectionAsync()
        {
            _suppressAutoReconnectAudit = true;
            try
            {
                if (IsConnected)
                {
                    await _service.DisconnectAsync();
                    return;
                }

                if (!TryNormalizeIPv4(IpAddress, out string normalizedIp))
                {
                    StatusMessage = $"Invalid IPv4 address: '{IpAddress}' (Expected format: 0.0.0.0 ~ 255.255.255.255)";
                    return;
                }

                if (Port < 1 || Port > 65535)
                {
                    StatusMessage = $"Invalid TCP port: {Port} (Expected range: 1 ~ 65535)";
                    return;
                }

                IpAddress = normalizedIp;
                _service.AutoReconnect = AutoReconnect;
                await _service.ConnectAsync(normalizedIp, Port);
            }
            catch (Exception ex)
            {
                StatusMessage = $"Connection failed: {ex.Message}";
            }
            finally
            {
                _suppressAutoReconnectAudit = false;
            }
        }

        private static bool TryNormalizeIPv4(string rawInput, out string normalizedIp)
        {
            normalizedIp = string.Empty;
            if (string.IsNullOrWhiteSpace(rawInput))
                return false;

            string candidate = rawInput.Trim();
            string[] parts = candidate.Split('.');
            if (parts.Length != 4)
                return false;

            foreach (string part in parts)
            {
                if (part.Length == 0 || part.Length > 3)
                    return false;

                foreach (char ch in part)
                {
                    if (ch < '0' || ch > '9')
                        return false;
                }

                if (!int.TryParse(part, out int octet) || octet < 0 || octet > 255)
                    return false;
            }

            if (!IPAddress.TryParse(candidate, out IPAddress parsed) || parsed.AddressFamily != AddressFamily.InterNetwork)
                return false;

            normalizedIp = parsed.ToString();
            return true;
        }

        private Task StartAsync() => ExecuteControlAsync(() => _service.StartAnalysisAsync(), "Analysis Started");

        private Task StopAsync() => ExecuteControlAsync(() => _service.StopAnalysisAsync(), "Analysis Stopped");

        private Task SwitchToOnlineAsync() => ExecuteControlAsync(() => _service.SetOnlineModeAsync(true), "Mode: Online");

        private Task SwitchToGrabAsync() => ExecuteControlAsync(() => _service.SetOnlineModeAsync(false), "Mode: Grab");

        private async Task ClearAlarmsAsync()
        {
            if (!_security.HasPermission(Security.UserRole.Supervisor))
            {
                StatusMessage = "Access Denied: Supervisor role required to clear alarms.";
                return;
            }

            var sig = await _security.RequestElectronicSignatureAsync(
                "Clear Warnings/Errors (Coil 2011)",
                Security.UserRole.Supervisor,
                PromptElectronicSignatureFallbackAsync);

            if (sig == null || !sig.IsVerified)
            {
                StatusMessage = "Electronic signature failed or cancelled.";
                return;
            }

            await ExecuteControlAsync(() => _service.ClearWarningsAndErrorsAsync(), "Warnings/Errors Cleared");
            await _logger.AppendSignedAuditAsync(
                OperatorId,
                "ALARM_CLEAR_2011",
                $"ErrorType={ErrorType}, Mode={CurrentMode}",
                sig);
        }

        private async Task ExecuteControlAsync(Func<Task> action, string successStatus)
        {
            try
            {
                await action();
                StatusMessage = successStatus;
            }
            catch (Exception ex)
            {
                StatusMessage = $"Command error: {ex.Message}";
            }
        }
    }
}