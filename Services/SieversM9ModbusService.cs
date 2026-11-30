
using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using NModbus;
using NovaniX_TOC.Models;


namespace NovaniX_TOC.Services
{
    public interface ISieversM9Service
    {
        bool IsConnected { get; }
        bool AutoReconnect { get; set; }
        bool WordSwapped { get; set; }
        byte UnitId { get; set; }

        event Action<SieversM9Telemetry> TelemetryUpdated;
        event Action<string> FaultOccurred;
        event Action<bool, int, string> ReconnectOutcomeOccurred;

        Task ConnectAsync(string ipAddress, int port, CancellationToken cancellationToken = default);
        Task DisconnectAsync();

        Task StartAnalysisAsync(CancellationToken cancellationToken = default);
        Task StopAnalysisAsync(CancellationToken cancellationToken = default);
        Task SetOnlineModeAsync(bool isOnline, CancellationToken cancellationToken = default);
        Task ClearWarningsAndErrorsAsync(CancellationToken cancellationToken = default);

        Task<ushort[]> ReadInputRegistersAsync(
            ushort startAddress,
            ushort count,
            CancellationToken cancellationToken = default);

        Task<ushort[]> ReadHoldingRegistersAsync(
            ushort startAddress,
            ushort count,
            CancellationToken cancellationToken = default);
    }

    public sealed class SieversM9ModbusService : ISieversM9Service, IDisposable
    {
        private readonly object _syncLock = new object();
        private TcpClient _tcpClient;
        private IModbusMaster _master;
        private CancellationTokenSource _pollCts;
        private Task _pollTask;

        private string _ipAddress = "192.168.0.100";
        private int _port = 502;
        private bool _manualDisconnect;

        public bool IsConnected
        {
            get
            {
                lock (_syncLock)
                {
                    return _tcpClient != null && _tcpClient.Connected && _master != null;
                }
            }
        }

        public bool AutoReconnect { get; set; } = true;
        public bool WordSwapped { get; set; }
        public byte UnitId { get; set; } = 1;
        public int PollIntervalMs { get; set; } = 1000;
        public int MaxReconnectAttempts { get; set; } = 10;

        public event Action<SieversM9Telemetry> TelemetryUpdated;
        public event Action<string> FaultOccurred;
        public event Action<bool, int, string> ReconnectOutcomeOccurred;

        public async Task ConnectAsync(string ipAddress, int port, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(ipAddress))
                throw new ArgumentException("IP address cannot be empty.", nameof(ipAddress));

            if (port < 1 || port > 65535)
                throw new ArgumentOutOfRangeException(nameof(port), "Port must be between 1 and 65535.");

            _ipAddress = ipAddress.Trim();
            _port = port;
            _manualDisconnect = false;

            await CloseConnectionCoreAsync();
            await OpenSocketAndMasterAsync(_ipAddress, _port, cancellationToken);
            StartPollingLoop();
        }

        public async Task DisconnectAsync()
        {
            _manualDisconnect = true;
            StopPollingLoop();
            await CloseConnectionCoreAsync();

            TelemetryUpdated?.Invoke(new SieversM9Telemetry
            {
                Timestamp = DateTime.Now,
                IsConnected = false,
                ModeName = "GRAB_MODE"
            });
        }

        private Task OpenSocketAndMasterAsync(string ip, int port, CancellationToken cancellationToken)
        {
            return Task.Run(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();

                var client = new TcpClient();
                client.ReceiveTimeout = 2000;
                client.SendTimeout = 2000;

                var connectTask = client.ConnectAsync(ip, port);
                connectTask.Wait(cancellationToken);

                if (!client.Connected)
                {
                    client.Close();
                    throw new SocketException((int)SocketError.TimedOut);
                }

                var factory = new ModbusFactory();
                var master = factory.CreateMaster(client);
                master.Transport.Retries = 1;
                master.Transport.ReadTimeout = 2000;
                master.Transport.WriteTimeout = 2000;

                lock (_syncLock)
                {
                    _tcpClient = client;
                    _master = master;
                }
            }, cancellationToken);
        }

        private Task CloseConnectionCoreAsync()
        {
            return Task.Run(() =>
            {
                lock (_syncLock)
                {
                    if (_master != null)
                    {
                        try { _master.Dispose(); } catch { }
                        _master = null;
                    }

                    if (_tcpClient != null)
                    {
                        try { _tcpClient.Close(); } catch { }
                        _tcpClient = null;
                    }
                }
            });
        }

        private void StartPollingLoop()
        {
            StopPollingLoop();
            _pollCts = new CancellationTokenSource();
            var ct = _pollCts.Token;
            _pollTask = Task.Run(() => PollLoopAsync(ct), ct);
        }

        private void StopPollingLoop()
        {
            var cts = _pollCts;
            _pollCts = null;
            if (cts != null)
            {
                try
                {
                    if (!cts.IsCancellationRequested)
                        cts.Cancel();
                }
                catch { }
                finally
                {
                    cts.Dispose();
                }
            }
        }

        private async Task PollLoopAsync(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    if (!IsConnected)
                    {
                        if (!_manualDisconnect && AutoReconnect)
                        {
                            bool reconnected = await TryReconnectAsync(ct);
                            if (!reconnected)
                                break;
                        }
                        else
                        {
                            await Task.Delay(Math.Max(250, PollIntervalMs), ct);
                            continue;
                        }
                    }

                    SieversM9Telemetry telemetry = await PollTelemetryOnceAsync(ct);
                    TelemetryUpdated?.Invoke(telemetry);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    await CloseConnectionCoreAsync();
                    TelemetryUpdated?.Invoke(new SieversM9Telemetry
                    {
                        Timestamp = DateTime.Now,
                        IsConnected = false,
                        HasError = true,
                        ModeName = "GRAB_MODE"
                    });
                    FaultOccurred?.Invoke($"Modbus poll fault: {ex.Message}");
                }

                try
                {
                    await Task.Delay(Math.Max(200, PollIntervalMs), ct);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }

        private async Task<bool> TryReconnectAsync(CancellationToken ct)
        {
            int attempts = Math.Max(1, MaxReconnectAttempts);
            for (int attempt = 1; attempt <= attempts; attempt++)
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    await CloseConnectionCoreAsync();
                    await OpenSocketAndMasterAsync(_ipAddress, _port, ct);
                    ReconnectOutcomeOccurred?.Invoke(true, attempt, $"Reconnected to {_ipAddress}:{_port}");
                    return true;
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    ReconnectOutcomeOccurred?.Invoke(false, attempt, $"Attempt {attempt}/{attempts} failed: {ex.Message}");
                    await Task.Delay(1500, ct);
                }
            }

            ReconnectOutcomeOccurred?.Invoke(false, attempts, $"EXHAUSTED: Failed to reconnect to {_ipAddress}:{_port}");
            return false;
        }

        private Task<SieversM9Telemetry> PollTelemetryOnceAsync(CancellationToken ct)
        {
            return Task.Run(() =>
            {
                ct.ThrowIfCancellationRequested();
                IModbusMaster master = GetMasterOrThrow();
                byte slaveId = UnitId;

                // 상태 레지스터(1000), 모드 레지스터(3099), 측정 레지스터(3300..3323)
                ushort[] statusRegs = master.ReadInputRegisters(slaveId, 1000, 1);
                ushort statusWord = statusRegs != null && statusRegs.Length > 0 ? statusRegs[0] : (ushort)0;

                ushort modeWord = 1;
                try
                {
                    ushort[] modeRegs = master.ReadInputRegisters(slaveId, 3099, 1);
                    if (modeRegs != null && modeRegs.Length > 0)
                        modeWord = modeRegs[0];
                }
                catch
                {
                    // 일부 구성에서 3099 미지원 시 기본 GRAB_MODE 값 유지
                }

                ushort[] measRegs = master.ReadInputRegisters(slaveId, 3300, 24);
                if (measRegs == null || measRegs.Length < 22)
                    throw new InvalidOperationException("Failed to read measurement input registers (3300..3323).");

                // signed short -> ushort 명시적 캐스팅 예시 (레지스터/비트 마스크 변환 안전 보장)
                short signedStatus = unchecked((short)statusWord);
                ushort safeStatusWord = unchecked((ushort)signedStatus);
                ushort errorCode = (ushort)((safeStatusWord >> 8) & 0x00FF);

                return new SieversM9Telemetry
                {
                    Timestamp = DateTime.Now,
                    IsConnected = true,
                    HasNewData = (safeStatusWord & (1 << 0)) != 0,
                    HasError = (safeStatusWord & (1 << 1)) != 0 || errorCode != 0,
                    IsStandby = (safeStatusWord & (1 << 2)) != 0,
                    Alarm1 = (safeStatusWord & (1 << 3)) != 0,
                    Alarm2 = (safeStatusWord & (1 << 4)) != 0,
                    Alarm3 = (safeStatusWord & (1 << 5)) != 0,
                    Alarm4 = (safeStatusWord & (1 << 6)) != 0,
                    ErrorType = errorCode,
                    ModeCode = modeWord,
                    ModeName = SieversM9Codec.DecodeMode(modeWord),
                    TocValue = SieversM9Codec.DecodeFloat(measRegs[0], measRegs[1], WordSwapped),
                    TocStream = measRegs[2],
                    TocUnit = SieversM9Codec.DecodeUnit(measRegs[3]),
                    TcValue = SieversM9Codec.DecodeFloat(measRegs[10], measRegs[11], WordSwapped),
                    TcStream = measRegs[12],
                    TcUnit = SieversM9Codec.DecodeUnit(measRegs[13]),
                    IcValue = SieversM9Codec.DecodeFloat(measRegs[20], measRegs[21], WordSwapped),
                    IcStream = measRegs.Length > 22 ? measRegs[22] : (ushort)0,
                    IcUnit = measRegs.Length > 23 ? SieversM9Codec.DecodeUnit(measRegs[23]) : "ppb"
                };
            }, ct);
        }

        public Task StartAnalysisAsync(CancellationToken cancellationToken = default)
        {
            return WriteCoilPulseAsync(2000, cancellationToken);
        }

        public Task StopAnalysisAsync(CancellationToken cancellationToken = default)
        {
            return WriteCoilPulseAsync(2001, cancellationToken);
        }

        public Task SetOnlineModeAsync(bool isOnline, CancellationToken cancellationToken = default)
        {
            return WriteSingleCoilAsync(2010, isOnline, cancellationToken);
        }

        public Task ClearWarningsAndErrorsAsync(CancellationToken cancellationToken = default)
        {
            return WriteCoilPulseAsync(2011, cancellationToken);
        }

        private Task WriteCoilPulseAsync(ushort coilAddress, CancellationToken cancellationToken)
        {
            return Task.Run(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                IModbusMaster master = GetMasterOrThrow();
                master.WriteSingleCoil(UnitId, coilAddress, true);
                Thread.Sleep(150);
                master.WriteSingleCoil(UnitId, coilAddress, false);
            }, cancellationToken);
        }

        private Task WriteSingleCoilAsync(ushort coilAddress, bool value, CancellationToken cancellationToken)
        {
            return Task.Run(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                IModbusMaster master = GetMasterOrThrow();
                master.WriteSingleCoil(UnitId, coilAddress, value);
            }, cancellationToken);
        }

        public Task<ushort[]> ReadInputRegistersAsync(
            ushort startAddress,
            ushort count,
            CancellationToken cancellationToken = default)
        {
            return Task.Run(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                IModbusMaster master = GetMasterOrThrow();
                return master.ReadInputRegisters(UnitId, startAddress, count);
            }, cancellationToken);
        }

        public Task<ushort[]> ReadHoldingRegistersAsync(
            ushort startAddress,
            ushort count,
            CancellationToken cancellationToken = default)
        {
            return Task.Run(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                IModbusMaster master = GetMasterOrThrow();
                return master.ReadHoldingRegisters(UnitId, startAddress, count);
            }, cancellationToken);
        }

        private IModbusMaster GetMasterOrThrow()
        {
            lock (_syncLock)
            {
                if (_master == null || _tcpClient == null || !_tcpClient.Connected)
                    throw new InvalidOperationException("Sievers M9 Modbus TCP client is not connected.");

                return _master;
            }
        }

        public void Dispose()
        {
            StopPollingLoop();
            CloseConnectionCoreAsync().GetAwaiter().GetResult();
        }
    }
}