using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Shapes;
using System.Globalization;
using NovaniX_TOC.Models;

namespace NovaniX_TOC.Views
{
    public partial class RecipeEditorWindow : Window
    {
        public ReagentRecipe ResultRecipe { get; private set; }

        public RecipeEditorWindow(ReagentRecipe source = null)
        {
            InitializeComponent();

            ResultRecipe = source == null
                ? new ReagentRecipe { RecipeId = $"RCP-{DateTime.Now:HHmm}" }
                : new ReagentRecipe
                {
                    RecipeId = source.RecipeId,
                    RecipeName = source.RecipeName,
                    TargetReagent = source.TargetReagent,
                    AnalyzerMethodName = source.AnalyzerMethodName,
                    IsOnlineMode = source.IsOnlineMode,
                    AcidFlowRateUlMin = source.AcidFlowRateUlMin,
                    OxidizerFlowRateUlMin = source.OxidizerFlowRateUlMin,
                    StabilizationSeconds = source.StabilizationSeconds,
                    SampleCount = source.SampleCount,
                    MaxTocLimitPpb = source.MaxTocLimitPpb
                };

            BindToControls();
        }

        private void BindToControls()
        {
            TxtRecipeId.Text = ResultRecipe.RecipeId;
            TxtRecipeName.Text = ResultRecipe.RecipeName;
            TxtTargetReagent.Text = ResultRecipe.TargetReagent;
            ChkOnlineMode.IsChecked = ResultRecipe.IsOnlineMode;
            TxtAcidFlow.Text = ResultRecipe.AcidFlowRateUlMin.ToString("F2", CultureInfo.InvariantCulture);
            TxtOxidizerFlow.Text = ResultRecipe.OxidizerFlowRateUlMin.ToString("F2", CultureInfo.InvariantCulture);
            TxtStabilizeSec.Text = ResultRecipe.StabilizationSeconds.ToString(CultureInfo.InvariantCulture);
            TxtSampleCount.Text = ResultRecipe.SampleCount.ToString(CultureInfo.InvariantCulture);
            TxtMaxTocLimit.Text = ResultRecipe.MaxTocLimitPpb.ToString("F1", CultureInfo.InvariantCulture);
        }

        private void OnAlphaTextFieldClick(object sender, MouseButtonEventArgs e)
        {
            if (!(sender is TextBox tb)) return;

            if (TouchInputHost.TryShowKeyboard(this, tb.Text, out string updatedText))
            {
                tb.Text = updatedText;
            }
        }

        private void OnNumericFieldClick(object sender, MouseButtonEventArgs e)
        {
            if (!(sender is TextBox tb)) return;

            double min = 0, max = 99999;
            var range = tb.Tag as string;
            if (!string.IsNullOrEmpty(range))
            {
                var parts = range.Split(',');
                if (parts.Length == 2)
                {
                    double.TryParse(parts[0], NumberStyles.Any, CultureInfo.InvariantCulture, out min);
                    double.TryParse(parts[1], NumberStyles.Any, CultureInfo.InvariantCulture, out max);
                }
            }

            if (TouchInputHost.TryShowNumberPad(this, tb.Text, min, max, out string updatedNumber))
            {
                tb.Text = updatedNumber;
            }
        }

        private void OnSaveClick(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(TxtRecipeName.Text) || string.IsNullOrWhiteSpace(TxtTargetReagent.Text))
            {
                MessageBox.Show("Recipe Name과 Target Reagent를 입력해 주세요.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            ResultRecipe.RecipeId = TxtRecipeId.Text.Trim();
            ResultRecipe.RecipeName = TxtRecipeName.Text.Trim();
            ResultRecipe.TargetReagent = TxtTargetReagent.Text.Trim();
            ResultRecipe.IsOnlineMode = ChkOnlineMode.IsChecked ?? true;

            double.TryParse(TxtAcidFlow.Text, NumberStyles.Any, CultureInfo.InvariantCulture, out double acid);
            double.TryParse(TxtOxidizerFlow.Text, NumberStyles.Any, CultureInfo.InvariantCulture, out double ox);
            int.TryParse(TxtStabilizeSec.Text, NumberStyles.Any, CultureInfo.InvariantCulture, out int stab);
            int.TryParse(TxtSampleCount.Text, NumberStyles.Any, CultureInfo.InvariantCulture, out int cnt);
            double.TryParse(TxtMaxTocLimit.Text, NumberStyles.Any, CultureInfo.InvariantCulture, out double limit);

            ResultRecipe.AcidFlowRateUlMin = acid;
            ResultRecipe.OxidizerFlowRateUlMin = ox;
            ResultRecipe.StabilizationSeconds = Math.Max(0, stab);
            ResultRecipe.SampleCount = Math.Max(1, cnt);
            ResultRecipe.MaxTocLimitPpb = Math.Max(0.03, limit);

            DialogResult = true;
            Close();
        }

        private void OnCancelClick(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
    }
}