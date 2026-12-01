using System;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using static NovaniX_TOC.Services.SieversDataLogger;
using NovaniX_TOC.Security;
using NovaniX_TOC.Services;
using NovaniX_TOC.Views;


namespace NovaniX_TOC.ViewModels
{
    public partial class SieversM9ViewModel
    {
        private readonly IPart11SecurityService _security = new Part11SecurityService();

        private IAsyncRelayCommand _refreshAuditTrailCommand;
        public IAsyncRelayCommand RefreshAuditTrailCommand
        {
            get { return _refreshAuditTrailCommand ?? (_refreshAuditTrailCommand = new AsyncRelayCommand(RefreshAuditTrailAsync)); }
        }

        private IAsyncRelayCommand _verifyAuditChainCommand;
        public IAsyncRelayCommand VerifyAuditChainCommand
        {
            get { return _verifyAuditChainCommand ?? (_verifyAuditChainCommand = new AsyncRelayCommand(VerifyAuditChainAsync)); }
        }

        public ObservableCollection<AuditTrailDisplayItem> AuditTrailEntries { get; } =
            new ObservableCollection<AuditTrailDisplayItem>();

        public string[] AuditSourceFilters { get; } = new[] { "ALL", "PART11_SIGNED", "GENERAL" };

        private string _selectedAuditSourceFilter = "ALL";
        public string SelectedAuditSourceFilter
        {
            get { return _selectedAuditSourceFilter; }
            set
            {
                if (SetProperty(ref _selectedAuditSourceFilter, value))
                {
                    _ = RefreshAuditTrailAsync();
                }
            }
        }

        private bool _canEditRecipes;
        public bool CanEditRecipes
        {
            get { return _canEditRecipes; }
            set { SetProperty(ref _canEditRecipes, value); }
        }

        private bool _canClearAlarms;
        public bool CanClearAlarms
        {
            get { return _canClearAlarms; }
            set { SetProperty(ref _canClearAlarms, value); }
        }

        private string _currentUserDisplay = "OP_01 (Operator)";
        public string CurrentUserDisplay
        {
            get { return _currentUserDisplay; }
            set { SetProperty(ref _currentUserDisplay, value); }
        }

        private string _operatorId = "OP_01";
        public string OperatorId
        {
            get { return _operatorId; }
            set { SetProperty(ref _operatorId, value); }
        }

        public void InitializeSecurityBindings()
        {
            RefreshPermissions();
            _security.SessionChanged += _ => RefreshPermissions();
        }

        private void RefreshPermissions()
        {
            var user = _security.CurrentUser;
            CurrentUserDisplay = user == null ? "Logged Out" : $"{user.UserId} ({user.Role})";
            OperatorId = user?.UserId ?? "GUEST";
            CanEditRecipes = _security.HasPermission(UserRole.Supervisor);
            CanClearAlarms = _security.HasPermission(UserRole.Supervisor);
        }

        public async Task RefreshAuditTrailAsync()
        {
            try
            {
                var list = await _logger.GetRecentAuditEntriesAsync(300);
                string filter = SelectedAuditSourceFilter ?? "ALL";

                Application.Current?.Dispatcher.BeginInvoke(new Action(() =>
                {
                    AuditTrailEntries.Clear();
                    foreach (var item in list)
                    {
                        if (filter == "ALL" || string.Equals(item.Source, filter, StringComparison.OrdinalIgnoreCase))
                        {
                            AuditTrailEntries.Add(item);
                        }
                    }
                }));
            }
            catch (Exception ex)
            {
                StatusMessage = $"Audit Trail load error: {ex.Message}";
            }
        }

        private async Task EditOrAddRecipeAsync(bool isNew)
        {
            if (!_security.HasPermission(UserRole.Supervisor))
            {
                StatusMessage = "Access Denied: Supervisor role required to modify recipes.";
                return;
            }

            var editor = new RecipeEditorWindow(isNew ? null : SelectedRecipe)
            {
                Owner = Application.Current?.MainWindow
            };

            if (editor.ShowDialog() != true)
                return;

            var sig = await _security.RequestElectronicSignatureAsync(
                isNew ? "Create Reagent Recipe" : "Modify Reagent Recipe",
                UserRole.Supervisor,
                PromptElectronicSignatureFallbackAsync);

            if (sig == null || !sig.IsVerified)
            {
                StatusMessage = "Electronic signature failed or cancelled.";
                return;
            }

            var updated = editor.ResultRecipe;
            if (isNew)
            {
                Recipes.Add(updated);
                SelectedRecipe = updated;
            }
            else if (SelectedRecipe != null)
            {
                int idx = Recipes.IndexOf(SelectedRecipe);
                if (idx >= 0) Recipes[idx] = updated;
                SelectedRecipe = updated;
            }

            await _recipeRepo.SaveAllAsync(Recipes);
            await _logger.AppendSignedAuditAsync(
                OperatorId,
                isNew ? "RECIPE_CREATE" : "RECIPE_UPDATE",
                $"Id={updated.RecipeId}, Name={updated.RecipeName}, Limit={updated.MaxTocLimitPpb}ppb",
                sig);

            await RefreshAuditTrailAsync();
            StatusMessage = $"Recipe '{updated.RecipeName}' saved & signed by {sig.SignerId}.";
        }

        private async Task VerifyAuditChainAsync()
        {
            var (isValid, tamperedId) = await _logger.VerifyIntegrityAsync();
            StatusMessage = isValid
                ? "Audit Trail SHA-256 Integrity Verified (OK)."
                : $"ALERT: Audit Trail Tampering Detected at Record ID #{tamperedId}!";
        }

        private Task<(bool ok, string userId, string password, string reason)> PromptElectronicSignatureFallbackAsync(
            string actionTitle,
            UserRole requiredRole)
        {
            var owner = Application.Current?.MainWindow;
            var dialog = new ElectronicSignatureWindow(actionTitle, requiredRole, OperatorId)
            {
                Owner = owner
            };

            bool? confirmed = dialog.ShowDialog();
            if (confirmed != true)
            {
                return Task.FromResult((false, string.Empty, string.Empty, string.Empty));
            }

            return Task.FromResult((
                true,
                dialog.EnteredUserId,
                dialog.EnteredPassword,
                dialog.EnteredReason));
        }
    }
}