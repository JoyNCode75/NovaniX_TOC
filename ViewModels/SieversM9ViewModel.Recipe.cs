using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NovaniX_TOC.Models;
using NovaniX_TOC.Services;


namespace NovaniX_TOC.ViewModels
{
    public partial class SieversM9ViewModel
    {
        private readonly SieversRecipeRepository _recipeRepo = new SieversRecipeRepository();
        private readonly SieversDataLogger _logger = new SieversDataLogger();
        private CancellationTokenSource _sequenceCts;

        private IRelayCommand<bool> _editOrAddRecipeCommand;
        public IRelayCommand<bool> EditOrAddRecipeCommand
        {
            get { return _editOrAddRecipeCommand ?? (_editOrAddRecipeCommand = new AsyncRelayCommand<bool>(EditOrAddRecipeAsync)); }
        }

        private IAsyncRelayCommand _runRecipeSequenceCommand;
        public IAsyncRelayCommand RunRecipeSequenceCommand
        {
            get { return _runRecipeSequenceCommand ?? (_runRecipeSequenceCommand = new AsyncRelayCommand(RunRecipeSequenceAsync)); }
        }

        private IRelayCommand _cancelRecipeSequenceCommand;
        public IRelayCommand CancelRecipeSequenceCommand
        {
            get { return _cancelRecipeSequenceCommand ?? (_cancelRecipeSequenceCommand = new RelayCommand(CancelRecipeSequence)); }
        }

        public ObservableCollection<ReagentRecipe> Recipes { get; } = new ObservableCollection<ReagentRecipe>();
        public ObservableCollection<MeasurementLogRecord> RecentRecords { get; } = new ObservableCollection<MeasurementLogRecord>();

        private ReagentRecipe _selectedRecipe;
        public ReagentRecipe SelectedRecipe
        {
            get { return _selectedRecipe; }
            set { SetProperty(ref _selectedRecipe, value); }
        }

        private string _batchLotNo = "LOT-2026-001";
        public string BatchLotNo
        {
            get { return _batchLotNo; }
            set { SetProperty(ref _batchLotNo, value); }
        }

        private string _sequenceState = "IDLE";
        public string SequenceState
        {
            get { return _sequenceState; }
            set { SetProperty(ref _sequenceState, value); }
        }

        private int _sequenceProgress;
        public int SequenceProgress
        {
            get { return _sequenceProgress; }
            set { SetProperty(ref _sequenceProgress, value); }
        }

        private bool _isSequenceRunning;
        public bool IsSequenceRunning
        {
            get { return _isSequenceRunning; }
            set { SetProperty(ref _isSequenceRunning, value); }
        }

        public async Task InitializeRecipesAsync()
        {
            var list = await _recipeRepo.LoadOrCreateDefaultAsync();
            Application.Current?.Dispatcher.BeginInvoke(new Action(() =>
            {
                Recipes.Clear();
                foreach (var item in list)
                {
                    Recipes.Add(item);
                }
                if (Recipes.Count > 0 && SelectedRecipe == null)
                {
                    SelectedRecipe = Recipes[0];
                }
            }));
        }

        private async Task RunRecipeSequenceAsync()
        {
            if (IsSequenceRunning)
                return;

            if (SelectedRecipe == null)
            {
                StatusMessage = "Select a reagent recipe first.";
                return;
            }

            if (!_service.IsConnected)
            {
                StatusMessage = "Connect to Sievers M9 before running a recipe sequence.";
                return;
            }

            IsSequenceRunning = true;
            SequenceProgress = 0;
            _sequenceCts = new CancellationTokenSource();
            var ct = _sequenceCts.Token;

            try
            {
                SequenceState = "SET_MODE";
                await _service.SetOnlineModeAsync(SelectedRecipe.IsOnlineMode, ct);
                SequenceProgress = 20;

                SequenceState = "START_ANALYSIS";
                await _service.StartAnalysisAsync(ct);
                SequenceProgress = 40;

                SequenceState = "STABILIZING";
                int stabSec = Math.Min(SelectedRecipe.StabilizationSeconds, 10);
                for (int i = 0; i < stabSec; i++)
                {
                    ct.ThrowIfCancellationRequested();
                    await Task.Delay(1000, ct);
                    SequenceProgress = 40 + (int)((i + 1) / (double)Math.Max(1, stabSec) * 30);
                }

                SequenceState = "READING_MEASUREMENT";
                ushort[] regs = await _service.ReadInputRegistersAsync(3300, 24, ct);
                float tocVal = SieversM9Codec.DecodeFloat(regs[0], regs[1], _service.WordSwapped);
                string tocUnit = SieversM9Codec.DecodeUnit(regs[2]);
                float tcVal = SieversM9Codec.DecodeFloat(regs[10], regs[11], _service.WordSwapped);
                float icVal = SieversM9Codec.DecodeFloat(regs[20], regs[21], _service.WordSwapped);
                SequenceProgress = 85;

                bool isPass = tocVal <= SelectedRecipe.MaxTocLimitPpb;
                var record = new MeasurementLogRecord
                {
                    Timestamp = DateTime.Now,
                    BatchLotNo = BatchLotNo,
                    RecipeId = SelectedRecipe.RecipeId,
                    RecipeName = SelectedRecipe.RecipeName,
                    TargetReagent = SelectedRecipe.TargetReagent,
                    Mode = SelectedRecipe.IsOnlineMode ? "ONLINE_MODE" : "GRAB_MODE",
                    TocValue = tocVal,
                    TocUnit = tocUnit,
                    TcValue = tcVal,
                    IcValue = icVal,
                    LimitPpb = SelectedRecipe.MaxTocLimitPpb,
                    IsPass = isPass
                };

                await _logger.AppendMeasurementAsync(record, ct);
                await _logger.LogAuditAsync(
                    OperatorId,
                    "RECIPE_RUN",
                    $"Recipe={SelectedRecipe.RecipeId}, Lot={BatchLotNo}, TOC={tocVal:F2}{tocUnit}, Pass={isPass}",
                    ct);

                Application.Current?.Dispatcher.BeginInvoke(new Action(() =>
                {
                    RecentRecords.Insert(0, record);
                    if (RecentRecords.Count > 200)
                    {
                        RecentRecords.RemoveAt(RecentRecords.Count - 1);
                    }
                }));

                SequenceProgress = 100;
                SequenceState = isPass ? "COMPLETED_PASS" : "COMPLETED_OOS";
                StatusMessage = $"Recipe '{SelectedRecipe.RecipeName}' finished: TOC={tocVal:F2} {tocUnit} ({(isPass ? "PASS" : "OOS")})";
            }
            catch (OperationCanceledException)
            {
                SequenceState = "CANCELLED";
                StatusMessage = "Recipe sequence cancelled.";
            }
            catch (Exception ex)
            {
                SequenceState = "FAULT";
                StatusMessage = $"Recipe sequence failed: {ex.Message}";
            }
            finally
            {
                IsSequenceRunning = false;
                if (_sequenceCts != null)
                {
                    _sequenceCts.Dispose();
                    _sequenceCts = null;
                }
            }
        }

        private void CancelRecipeSequence()
        {
            if (_sequenceCts != null && !_sequenceCts.IsCancellationRequested)
            {
                _sequenceCts.Cancel();
            }
        }
    }
}