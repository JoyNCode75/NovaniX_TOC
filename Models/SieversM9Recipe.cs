using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
//using System.Text.Json;
using System.Threading.Tasks;
using System.IO;
using System.Web.Script.Serialization;

namespace NovaniX_TOC.Models
{
    public sealed class ReagentRecipe
    {
        public string RecipeId { get; set; } = string.Empty;
        public string RecipeName { get; set; } = string.Empty;
        public string TargetReagent { get; set; } = string.Empty;
        public string AnalyzerMethodName { get; set; } = string.Empty;
        public bool IsOnlineMode { get; set; } = true;
        public double AcidFlowRateUlMin { get; set; } = 0.5;
        public double OxidizerFlowRateUlMin { get; set; } = 0.5;
        public int StabilizationSeconds { get; set; } = 120;
        public int SampleCount { get; set; } = 3;
        public double MaxTocLimitPpb { get; set; } = 500.0;
    }

    public sealed class SieversRecipeRepository
    {
        private readonly string _filePath;
        private readonly object _fileLock = new object();

        public SieversRecipeRepository(string configDirectory = "Config")
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string resolvedDir = Path.IsPathRooted(configDirectory)
                ? configDirectory
                : Path.Combine(baseDir, configDirectory);

            Directory.CreateDirectory(resolvedDir);
            _filePath = Path.Combine(resolvedDir, "TOC_Recipes.json");
        }

        public Task<List<ReagentRecipe>> LoadOrCreateDefaultAsync()
        {
            return Task.Run(() =>
            {
                lock (_fileLock)
                {
                    if (!File.Exists(_filePath))
                    {
                        var defaults = CreateDefaultRecipes();
                        SaveInternal(defaults);
                        return defaults;
                    }

                    string json = File.ReadAllText(_filePath, Encoding.UTF8);
                    if (string.IsNullOrWhiteSpace(json))
                    {
                        return new List<ReagentRecipe>();
                    }

                    var serializer = new JavaScriptSerializer
                    {
                        MaxJsonLength = int.MaxValue
                    };
                    var loaded = serializer.Deserialize<List<ReagentRecipe>>(json);
                    return loaded ?? new List<ReagentRecipe>();
                }
            });
        }

        public Task SaveAsync(IEnumerable<ReagentRecipe> recipes)
        {
            return Task.Run(() =>
            {
                lock (_fileLock)
                {
                    SaveInternal(recipes ?? new List<ReagentRecipe>());
                }
            });
        }

        private void SaveInternal(IEnumerable<ReagentRecipe> recipes)
        {
            var list = new List<ReagentRecipe>(recipes);
            var serializer = new JavaScriptSerializer
            {
                MaxJsonLength = int.MaxValue
            };
            string compactJson = serializer.Serialize(list);
            string formattedJson = FormatJsonPretty(compactJson);
            File.WriteAllText(_filePath, formattedJson, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        }

        private static List<ReagentRecipe> CreateDefaultRecipes()
        {
            return new List<ReagentRecipe>
            {
                new ReagentRecipe
                {
                    RecipeId = "RCP-01",
                    RecipeName = "UPW / WFI 고순도수 측정",
                    TargetReagent = "WFI (주사용수)",
                    AnalyzerMethodName = "WFI_ONLINE",
                    IsOnlineMode = true,
                    AcidFlowRateUlMin = 0.3,
                    OxidizerFlowRateUlMin = 0.5,
                    StabilizationSeconds = 180,
                    SampleCount = 3,
                    MaxTocLimitPpb = 500.0
                },
                new ReagentRecipe
                {
                    RecipeId = "RCP-02",
                    RecipeName = "일반 정제수 (PW) Grab 검증",
                    TargetReagent = "Purified Water",
                    AnalyzerMethodName = "PW_GRAB",
                    IsOnlineMode = false,
                    AcidFlowRateUlMin = 1.0,
                    OxidizerFlowRateUlMin = 1.4,
                    StabilizationSeconds = 240,
                    SampleCount = 4,
                    MaxTocLimitPpb = 500.0
                }
            };
        }

        private static string FormatJsonPretty(string json)
        {
            if (string.IsNullOrEmpty(json))
                return string.Empty;

            var sb = new StringBuilder(json.Length * 2);
            int indent = 0;
            bool inQuotes = false;
            bool escaped = false;

            for (int i = 0; i < json.Length; i++)
            {
                char ch = json[i];

                if (escaped)
                {
                    sb.Append(ch);
                    escaped = false;
                    continue;
                }

                if (ch == '\\' && inQuotes)
                {
                    sb.Append(ch);
                    escaped = true;
                    continue;
                }

                if (ch == '"')
                {
                    sb.Append(ch);
                    inQuotes = !inQuotes;
                    continue;
                }

                if (inQuotes)
                {
                    sb.Append(ch);
                    continue;
                }

                switch (ch)
                {
                    case '{':
                    case '[':
                        sb.Append(ch);
                        sb.AppendLine();
                        indent++;
                        sb.Append(new string(' ', indent * 2));
                        break;
                    case '}':
                    case ']':
                        sb.AppendLine();
                        indent = Math.Max(0, indent - 1);
                        sb.Append(new string(' ', indent * 2));
                        sb.Append(ch);
                        break;
                    case ',':
                        sb.Append(ch);
                        sb.AppendLine();
                        sb.Append(new string(' ', indent * 2));
                        break;
                    case ':':
                        sb.Append(": ");
                        break;
                    default:
                        if (!char.IsWhiteSpace(ch))
                        {
                            sb.Append(ch);
                        }
                        break;
                }
            }

            return sb.ToString();
        }
    }
}