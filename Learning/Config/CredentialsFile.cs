using Microsoft.Extensions.Configuration.Json;
using Microsoft.Extensions.Configuration.Memory;

namespace LearningBackendAPI.Config
{
    /// <summary>
    /// Loads secrets from one INI-style credentials file kept outside the project (path in AWS:ProfilesLocation) and
    /// feeds them into IConfiguration under the keys the app already reads, so no service has to change:
    ///
    ///   [default]                      (the section named by AWS:Profile)
    ///   aws_access_key_id     = ...    -> AWS_ACCESS_KEY_ID
    ///   aws_secret_access_key = ...    -> AWS_SECRET_ACCESS_KEY
    ///   aws_bucket_name       = ...    -> AWS_BUCKET_NAME
    ///   region                = ...    -> AWS_REGION            (optional)
    ///   [mongodb]
    ///   connection_string     = ...    -> MongoDB:ConnectionString
    ///   database_name         = ...    -> MongoDB:DatabaseName  (optional)
    ///   [admin]
    ///   email                 = ...    -> Admin:Email
    ///   password              = ...    -> Admin:Password
    ///   [jwt]
    ///   secret                = ...    -> Jwt:Secret
    ///
    /// Precedence: environment variables / command line  >  credentials file  >  appsettings.{Environment}.json  >  appsettings.json.
    /// Empty values are skipped, so a blank AWS key falls back to the AWS SDK's default chain (the server's IAM role).
    /// No path configured = nothing loaded (the app keeps working from appsettings / environment variables).
    /// A configured path that doesn't exist stops startup, so a server never runs half-configured.
    /// Values are never logged.
    /// </summary>
    public static class CredentialsFile
    {
        public const string LocationKey = "AWS:ProfilesLocation";
        public const string ProfileKey = "AWS:Profile";

        // section -> (file key -> configuration key). "{profile}" is replaced by AWS:Profile
        private static readonly Dictionary<string, Dictionary<string, string>> Map = new(StringComparer.OrdinalIgnoreCase)
        {
            ["{profile}"] = new(StringComparer.OrdinalIgnoreCase)
            {
                ["aws_access_key_id"] = "AWS_ACCESS_KEY_ID",
                ["aws_secret_access_key"] = "AWS_SECRET_ACCESS_KEY",
                ["aws_bucket_name"] = "AWS_BUCKET_NAME",
                ["region"] = "AWS_REGION",
                ["aws_region"] = "AWS_REGION"
            },
            ["mongodb"] = new(StringComparer.OrdinalIgnoreCase)
            {
                ["connection_string"] = "MongoDB:ConnectionString",
                ["database_name"] = "MongoDB:DatabaseName"
            },
            ["admin"] = new(StringComparer.OrdinalIgnoreCase)
            {
                ["email"] = "Admin:Email",
                ["password"] = "Admin:Password"
            },
            ["jwt"] = new(StringComparer.OrdinalIgnoreCase)
            {
                ["secret"] = "Jwt:Secret"
            }
        };

        public static WebApplicationBuilder AddCredentialsFile(this WebApplicationBuilder builder)
        {
            var configuration = builder.Configuration;
            var location = configuration[LocationKey];
            if (string.IsNullOrWhiteSpace(location))
            {
                return builder;
            }

            var path = Path.GetFullPath(Environment.ExpandEnvironmentVariables(location.Trim()), builder.Environment.ContentRootPath);
            if (!File.Exists(path))
            {
                throw new InvalidOperationException($"Credentials file not found: {path} (set by {LocationKey})");
            }
            WarnIfUnsafe(path, builder.Environment.ContentRootPath);

            var profile = string.IsNullOrWhiteSpace(configuration[ProfileKey]) ? "default" : configuration[ProfileKey]!.Trim();
            var values = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
            foreach (var (section, entries) in Read(path))
            {
                var mapKey = string.Equals(section, profile, StringComparison.OrdinalIgnoreCase) ? "{profile}" : section;
                if (!Map.TryGetValue(mapKey, out var keys))
                {
                    continue;
                }
                foreach (var (key, value) in entries)
                {
                    if (keys.TryGetValue(key, out var configKey) && !string.IsNullOrWhiteSpace(value))
                    {
                        values[configKey] = value;
                    }
                }
            }

            // After the appsettings files (so the file wins over them), before environment variables and the command line
            var sources = configuration.Sources;
            var lastJson = -1;
            for (var i = 0; i < sources.Count; i++)
            {
                if (sources[i] is JsonConfigurationSource) lastJson = i;
            }
            sources.Insert(lastJson + 1, new MemoryConfigurationSource { InitialData = values });
            Console.WriteLine($"Credentials loaded from {path} ({values.Count} values, profile '{profile}')");
            return builder;
        }

        // Minimal INI reader: [section], key = value, # / ; comments, optional quotes around the value
        private static Dictionary<string, Dictionary<string, string>> Read(string path)
        {
            var result = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
            var current = "";
            foreach (var raw in File.ReadAllLines(path))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line[0] == '#' || line[0] == ';')
                {
                    continue;
                }
                if (line[0] == '[' && line[^1] == ']')
                {
                    current = line[1..^1].Trim();
                    continue;
                }
                var eq = line.IndexOf('=');
                if (eq <= 0)
                {
                    continue;
                }
                var key = line[..eq].Trim();
                var value = line[(eq + 1)..].Trim();
                if (value.Length >= 2 && (value[0] == '"' && value[^1] == '"' || value[0] == '\'' && value[^1] == '\''))
                {
                    value = value[1..^1];
                }
                if (!result.TryGetValue(current, out var section))
                {
                    result[current] = section = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                }
                section[key] = value;
            }
            return result;
        }

        private static void WarnIfUnsafe(string path, string contentRoot)
        {
            var root = Path.GetFullPath(contentRoot).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (path.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            {
                Console.WriteLine("WARNING: the credentials file is inside the application folder - keep it outside, where it can't be deployed or committed.");
            }
            if (!OperatingSystem.IsWindows())
            {
                var mode = File.GetUnixFileMode(path);
                if ((mode & (UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.OtherRead | UnixFileMode.OtherWrite)) != 0)
                {
                    Console.WriteLine("WARNING: the credentials file can be read by other users - run: chmod 600 " + path);
                }
            }
        }
    }
}
