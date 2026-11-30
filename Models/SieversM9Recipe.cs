using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;
using Newtonsoft.Json;


namespace NovaniX_TOC.Models
{
    public sealed class RecipeDocument
    {
        [JsonProperty("version")]
        public int Version { get; set; } = 1;

        [JsonProperty("updatedAt")]
        public DateTime UpdatedAt { get; set; } = DateTime.Now;

        [JsonProperty("recipes")]
        public List<ReagentRecipe> Recipes { get; set; } = new List<ReagentRecipe>();
    }

    public sealed class ReagentRecipe
    {
        [JsonProperty("recipeId")]
        public string RecipeId { get; set; } = string.Empty;

        [JsonProperty("recipeName")]
        public string RecipeName { get; set; } = string.Empty;

        [JsonProperty("targetReagent")]
        public string TargetReagent { get; set; } = string.Empty;

        [JsonProperty("analyzerMethodName")]
        public string AnalyzerMethodName { get; set; } = "Sievers_M9_Std";

        [JsonProperty("isOnlineMode")]
        public bool IsOnlineMode { get; set; } = true;

        [JsonProperty("acidFlowRateUlMin")]
        public double AcidFlowRateUlMin { get; set; } = 1.5;

        [JsonProperty("oxidizerFlowRateUlMin")]
        public double OxidizerFlowRateUlMin { get; set; } = 3.0;

        [JsonProperty("stabilizationSeconds")]
        public int StabilizationSeconds { get; set; } = 5;

        [JsonProperty("sampleCount")]
        public int SampleCount { get; set; } = 1;

        [JsonProperty("maxTocLimitPpb")]
        public double MaxTocLimitPpb { get; set; } = 500.0;

        public ReagentRecipe Clone()
        {
            return new ReagentRecipe
            {
                RecipeId = RecipeId,
                RecipeName = RecipeName,
                TargetReagent = TargetReagent,
                AnalyzerMethodName = AnalyzerMethodName,
                IsOnlineMode = IsOnlineMode,
                AcidFlowRateUlMin = AcidFlowRateUlMin,
                OxidizerFlowRateUlMin = OxidizerFlowRateUlMin,
                StabilizationSeconds = StabilizationSeconds,
                SampleCount = SampleCount,
                MaxTocLimitPpb = MaxTocLimitPpb
            };
        }
    }

    public sealed class SieversRecipeRepository
    {
        private static readonly JsonSerializerSettings JsonSettings = new JsonSerializerSettings
        {
            Formatting = Formatting.Indented,
            MissingMemberHandling = MissingMemberHandling.Ignore,
            NullValueHandling = NullValueHandling.Include
        };

        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

        private readonly string _recipeFilePath;
        private readonly SemaphoreSlim _ioLock = new SemaphoreSlim(1, 1);

        public SieversRecipeRepository(string recipeFilePath = null)
        {
            _recipeFilePath = string.IsNullOrWhiteSpace(recipeFilePath)
                ? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "TOC_Recipes.json")
                : recipeFilePath;
        }

        public string RecipeFilePath => _recipeFilePath;

        public async Task<List<ReagentRecipe>> LoadOrCreateDefaultAsync(CancellationToken cancellationToken = default)
        {
            await _ioLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                EnsureDirectoryExists(_recipeFilePath);

                if (!File.Exists(_recipeFilePath))
                {
                    var defaults = CreateDefaultRecipes();
                    await SaveInternalAsync(defaults, cancellationToken).ConfigureAwait(false);
                    return defaults;
                }

                string json;
                using (var reader = new StreamReader(_recipeFilePath, Utf8NoBom))
                {
                    json = await reader.ReadToEndAsync().ConfigureAwait(false);
                }

                if (string.IsNullOrWhiteSpace(json))
                {
                    var defaults = CreateDefaultRecipes();
                    await SaveInternalAsync(defaults, cancellationToken).ConfigureAwait(false);
                    return defaults;
                }

                var loaded = DeserializeRecipes(json);
                if (loaded == null || loaded.Count == 0)
                {
                    var defaults = CreateDefaultRecipes();
                    await SaveInternalAsync(defaults, cancellationToken).ConfigureAwait(false);
                    return defaults;
                }

                return loaded;
            }
            catch (JsonException)
            {
                var defaults = CreateDefaultRecipes();
                await SaveInternalAsync(defaults, cancellationToken).ConfigureAwait(false);
                return defaults;
            }
            finally
            {
                _ioLock.Release();
            }
        }

        public async Task SaveAllAsync(IEnumerable<ReagentRecipe> recipes, CancellationToken cancellationToken = default)
        {
            var list = recipes != null ? new List<ReagentRecipe>(recipes) : new List<ReagentRecipe>();

            await _ioLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                EnsureDirectoryExists(_recipeFilePath);
                await SaveInternalAsync(list, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                _ioLock.Release();
            }
        }

        public static string SerializeDocument(IEnumerable<ReagentRecipe> recipes)
        {
            var doc = new RecipeDocument
            {
                Version = 1,
                UpdatedAt = DateTime.Now,
                Recipes = recipes != null ? new List<ReagentRecipe>(recipes) : new List<ReagentRecipe>()
            };

            return JsonConvert.SerializeObject(doc, JsonSettings);
        }

        public static List<ReagentRecipe> DeserializeRecipes(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
                return new List<ReagentRecipe>();

            string trimmed = json.TrimStart();
            if (trimmed.StartsWith("["))
            {
                var directList = JsonConvert.DeserializeObject<List<ReagentRecipe>>(json, JsonSettings);
                return directList ?? new List<ReagentRecipe>();
            }

            var doc = JsonConvert.DeserializeObject<RecipeDocument>(json, JsonSettings);
            if (doc != null && doc.Recipes != null)
            {
                return doc.Recipes;
            }

            return new List<ReagentRecipe>();
        }

        private async Task SaveInternalAsync(List<ReagentRecipe> recipes, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string json = SerializeDocument(recipes);
            string tempPath = _recipeFilePath + ".tmp";

            using (var writer = new StreamWriter(tempPath, append: false, encoding: Utf8NoBom))
            {
                await writer.WriteAsync(json).ConfigureAwait(false);
                await writer.FlushAsync().ConfigureAwait(false);
            }

            if (File.Exists(_recipeFilePath))
            {
                File.Delete(_recipeFilePath);
            }
            File.Move(tempPath, _recipeFilePath);
        }

        private static void EnsureDirectoryExists(string filePath)
        {
            string dir = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrWhiteSpace(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }
        }

        private static List<ReagentRecipe> CreateDefaultRecipes()
        {
            return new List<ReagentRecipe>
            {
                new ReagentRecipe
                {
                    RecipeId = "RCP-WFI-01",
                    RecipeName = "WFI Online Standard",
                    TargetReagent = "WFI / Purified Water",
                    AnalyzerMethodName = "Sievers_M9_Std",
                    IsOnlineMode = true,
                    AcidFlowRateUlMin = 1.5,
                    OxidizerFlowRateUlMin = 3.0,
                    StabilizationSeconds = 5,
                    SampleCount = 1,
                    MaxTocLimitPpb = 500.0
                },
                new ReagentRecipe
                {
                    RecipeId = "RCP-GRAB-01",
                    RecipeName = "Grab Vial Standard",
                    TargetReagent = "Sample Vial",
                    AnalyzerMethodName = "Sievers_M9_Grab",
                    IsOnlineMode = false,
                    AcidFlowRateUlMin = 1.5,
                    OxidizerFlowRateUlMin = 3.0,
                    StabilizationSeconds = 5,
                    SampleCount = 1,
                    MaxTocLimitPpb = 500.0
                }
            };
        }
    }
}