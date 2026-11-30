using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NovaniX_TOC.Models;


namespace NovaniX_TOC.Services
{
    public enum GrabSequencePhase
    {
        Idle = 0,
        EnsureGrabMode = 1,
        MoveToVial = 2,
        DispenseOrAspirate = 3,
        StartMeasurement = 4,
        WaitStabilization = 5,
        ReadResultAndLog = 6,
        ReturnHomeOrRinse = 7,
        Completed = 8,
        Faulted = 9,
        Cancelled = 10
    }

    public sealed class GrabSequenceStatus
    {
        public GrabSequencePhase Phase { get; set; } = GrabSequencePhase.Idle;
        public int CurrentVialIndex { get; set; }
        public int ProgressPercent { get; set; }
        public string Message { get; set; } = "Ready";
        public float LastTocValue { get; set; }
        public string LastTocUnit { get; set; } = "ppb";
        public bool LastPass { get; set; }
        public DateTime UpdatedAt { get; set; } = DateTime.Now;
    }

    public interface IExternalAutosamplerDriver
    {
        Task MoveToVialAsync(int vialIndex, CancellationToken cancellationToken);
        Task PrepareSampleAsync(int vialIndex, CancellationToken cancellationToken);
        Task ReturnHomeOrRinseAsync(CancellationToken cancellationToken);
    }

    public sealed class SieversM9GrabModbusAdapter
    {
        private readonly ISieversM9Service _modbusService;
        private readonly SieversDataLogger _logger;
        private readonly IExternalAutosamplerDriver _autosampler;

        private GrabSequenceStatus _currentStatus = new GrabSequenceStatus();
        public GrabSequenceStatus CurrentStatus
        {
            get { return _currentStatus; }
            private set { _currentStatus = value; }
        }

        public event Action<GrabSequenceStatus> StatusChanged;

        public SieversM9GrabModbusAdapter(
            ISieversM9Service modbusService,
            SieversDataLogger logger = null,
            IExternalAutosamplerDriver autosampler = null)
        {
            _modbusService = modbusService ?? throw new ArgumentNullException(nameof(modbusService));
            _logger = logger ?? new SieversDataLogger();
            _autosampler = autosampler;
        }

        private void ReportStatus(
            GrabSequencePhase phase,
            int vialIndex,
            int progress,
            string message,
            float tocValue = 0f,
            string tocUnit = "ppb",
            bool isPass = false)
        {
            var snapshot = new GrabSequenceStatus
            {
                Phase = phase,
                CurrentVialIndex = vialIndex,
                ProgressPercent = progress,
                Message = message ?? string.Empty,
                LastTocValue = tocValue,
                LastTocUnit = tocUnit ?? "ppb",
                LastPass = isPass,
                UpdatedAt = DateTime.Now
            };

            _currentStatus = snapshot;
            StatusChanged?.Invoke(snapshot);
        }

        public async Task<GrabSequenceStatus> ExecuteGrabSampleAsync(
            int vialIndex,
            string batchLotNo,
            ReagentRecipe recipe,
            string operatorId,
            int stabilizationSeconds = 5,
            CancellationToken cancellationToken = default)
        {
            if (recipe == null)
                throw new ArgumentNullException(nameof(recipe));

            if (!_modbusService.IsConnected)
                throw new InvalidOperationException("Sievers M9 Modbus connection is not active.");

            try
            {
                ReportStatus(GrabSequencePhase.EnsureGrabMode, vialIndex, 10, "Switching Sievers M9 to GRAB mode...");
                await _modbusService.SetOnlineModeAsync(false, cancellationToken);

                if (_autosampler != null)
                {
                    ReportStatus(GrabSequencePhase.MoveToVial, vialIndex, 25, $"Moving autosampler to vial #{vialIndex}...");
                    await _autosampler.MoveToVialAsync(vialIndex, cancellationToken);

                    ReportStatus(GrabSequencePhase.DispenseOrAspirate, vialIndex, 40, $"Preparing sample for vial #{vialIndex}...");
                    await _autosampler.PrepareSampleAsync(vialIndex, cancellationToken);
                }

                ReportStatus(GrabSequencePhase.StartMeasurement, vialIndex, 55, "Starting Sievers M9 grab analysis...");
                await _modbusService.StartAnalysisAsync(cancellationToken);

                ReportStatus(GrabSequencePhase.WaitStabilization, vialIndex, 60, $"Stabilizing for {stabilizationSeconds}s...");
                int safeSec = Math.Max(1, Math.Min(stabilizationSeconds, 30));
                for (int i = 0; i < safeSec; i++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    await Task.Delay(1000, cancellationToken);
                    int pct = 60 + (int)((i + 1) / (double)safeSec * 20);
                    ReportStatus(GrabSequencePhase.WaitStabilization, vialIndex, pct, $"Stabilizing ({i + 1}/{safeSec}s)...");
                }

                ReportStatus(GrabSequencePhase.ReadResultAndLog, vialIndex, 85, "Reading TOC/TC/IC registers...");
                ushort[] regs = await _modbusService.ReadInputRegistersAsync(3300, 24, cancellationToken);
                if (regs == null || regs.Length < 22)
                    throw new InvalidOperationException("Insufficient Modbus register data returned from 3300..3323.");

                float tocVal = SieversM9Codec.DecodeFloat(regs[0], regs[1], _modbusService.WordSwapped);
                string tocUnit = SieversM9Codec.DecodeUnit(regs[2]);
                float tcVal = SieversM9Codec.DecodeFloat(regs[10], regs[11], _modbusService.WordSwapped);
                float icVal = SieversM9Codec.DecodeFloat(regs[20], regs[21], _modbusService.WordSwapped);

                bool isPass = tocVal <= recipe.MaxTocLimitPpb;

                var record = new MeasurementLogRecord
                {
                    Timestamp = DateTime.Now,
                    BatchLotNo = batchLotNo ?? string.Empty,
                    RecipeId = recipe.RecipeId ?? string.Empty,
                    RecipeName = recipe.RecipeName ?? string.Empty,
                    TargetReagent = recipe.TargetReagent ?? string.Empty,
                    Mode = "GRAB_MODE",
                    TocValue = tocVal,
                    TocUnit = tocUnit,
                    TcValue = tcVal,
                    IcValue = icVal,
                    LimitPpb = recipe.MaxTocLimitPpb,
                    IsPass = isPass
                };

                await _logger.AppendMeasurementAsync(record, cancellationToken);
                await _logger.LogAuditAsync(
                    operatorId ?? "OP_01",
                    "GRAB_SAMPLE_RUN",
                    $"Vial={vialIndex}, Recipe={recipe.RecipeId}, Lot={batchLotNo}, TOC={tocVal:F2}{tocUnit}, Pass={isPass}",
                    cancellationToken);

                if (_autosampler != null)
                {
                    ReportStatus(GrabSequencePhase.ReturnHomeOrRinse, vialIndex, 95, "Returning autosampler to home / rinse...");
                    await _autosampler.ReturnHomeOrRinseAsync(cancellationToken);
                }

                string finalMsg = $"Vial #{vialIndex} completed: TOC={tocVal:F2} {tocUnit} ({(isPass ? "PASS" : "OOS")})";
                ReportStatus(GrabSequencePhase.Completed, vialIndex, 100, finalMsg, tocVal, tocUnit, isPass);
                return _currentStatus;
            }
            catch (OperationCanceledException)
            {
                ReportStatus(GrabSequencePhase.Cancelled, vialIndex, _currentStatus.ProgressPercent, "Grab sequence cancelled.");
                throw;
            }
            catch (Exception ex)
            {
                ReportStatus(GrabSequencePhase.Faulted, vialIndex, _currentStatus.ProgressPercent, $"Grab sequence fault: {ex.Message}");
                throw;
            }
        }
    }
}