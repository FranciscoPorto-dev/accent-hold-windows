using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;

namespace AccentHold
{
    // Only the stable release of this repository may supply an update.
    [DataContract]
    internal sealed class Release
    {
        private const string Repo = "FranciscoPorto-dev/accent-hold-windows";
        private const string Latest = "https://api.github.com/repos/" + Repo + "/releases/latest";
        private const int MaxSize = 8 * 1024 * 1024;

        [DataContract]
        private sealed class Asset
        {
            [DataMember(IsRequired = true)] public string name { get; set; }
            [DataMember(IsRequired = true)] public string state { get; set; }
            [DataMember(IsRequired = true)] public int size { get; set; }
            [DataMember] public string digest { get; set; }
            [DataMember(IsRequired = true)] public string browser_download_url { get; set; }
        }

        [DataMember(IsRequired = true)] private string tag_name { get; set; }
        [DataMember(IsRequired = true)] private bool draft { get; set; }
        [DataMember(IsRequired = true)] private bool prerelease { get; set; }
        [DataMember(IsRequired = true)] private Asset[] assets { get; set; }
        private Asset binary;

        public Version Version { get; private set; }
        public string Tag { get { return tag_name; } }
        public static Version Installed { get { return typeof(Release).Assembly.GetName().Version; } }

        // All network I/O runs on a worker thread, away from the keyboard hook.
        private static byte[] Fetch(string url)
        {
            if (ServicePointManager.SecurityProtocol != SecurityProtocolType.SystemDefault)
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            using (var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }))
            {
                client.Timeout = TimeSpan.FromSeconds(30);
                client.MaxResponseContentBufferSize = MaxSize;
                client.DefaultRequestHeaders.UserAgent.ParseAdd("AccentHold-Windows");
                using (var response = client.GetAsync(url).GetAwaiter().GetResult())
                {
                    if (response.IsSuccessStatusCode)
                        return response.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult();

                    // GitHub serves release binaries via a temporary CDN URL.
                    Uri redirect = response.Headers.Location;
                    if (url == Latest || response.StatusCode != HttpStatusCode.Found ||
                        redirect == null || !redirect.IsAbsoluteUri || redirect.Scheme != "https" ||
                        !redirect.IsDefaultPort || redirect.Host != "release-assets.githubusercontent.com")
                        throw new InvalidDataException("Unexpected release response.");
                    return client.GetByteArrayAsync(redirect).GetAwaiter().GetResult();
                }
            }
        }

        public static Release LatestStable() { return Parse(Fetch(Latest)); }

        internal static Release Parse(byte[] json)
        {
            Release release;
            using (var stream = new MemoryStream(json))
                release = (Release)new DataContractJsonSerializer(typeof(Release)).ReadObject(stream);

            Version version;
            if (release == null || release.draft || release.prerelease || release.assets == null ||
                String.IsNullOrEmpty(release.Tag) || !Version.TryParse(release.Tag.Substring(1), out version) ||
                version.Build < 0 || version.Revision >= 0 || release.Tag != "v" + version)
                throw new InvalidDataException("Expected a stable vMAJOR.MINOR.PATCH release.");

            release.Version = new Version(version.Major, version.Minor, version.Build, 0);
            string url = "https://github.com/" + Repo + "/releases/download/" + release.Tag + "/AccentHold.exe";
            foreach (var asset in release.assets)
            {
                if (asset == null || asset.name != "AccentHold.exe") continue;
                if (release.binary != null || asset.state != "uploaded" || asset.browser_download_url != url ||
                    asset.size <= 0 || asset.size > MaxSize || asset.digest == null ||
                    !System.Text.RegularExpressions.Regex.IsMatch(asset.digest, @"\Asha256:[a-f0-9]{64}\z"))
                    throw new InvalidDataException("Invalid Windows release asset.");
                release.binary = asset;
            }
            if (release.binary == null) throw new InvalidDataException("No Windows release asset.");
            return release;
        }

        public byte[] Download()
        {
            var bytes = Fetch(binary.browser_download_url);
            Verify(bytes);
            return bytes;
        }

        internal void Verify(byte[] bytes)
        {
            using (var sha = SHA256.Create())
            {
                string hash = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
                if (bytes.Length != binary.size || "sha256:" + hash != binary.digest)
                    throw new InvalidDataException("Download does not match the GitHub release.");
            }
        }

        // Leave the previous build beside the executable for manual recovery.
        public void Install(byte[] bytes, string path)
        {
            if (Version <= Installed) throw new InvalidOperationException("Update is not newer.");
            Verify(bytes);
            string staged = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            string backup = path + ".previous";
            try
            {
                using (var output = new FileStream(staged, FileMode.CreateNew, FileAccess.Write))
                    output.Write(bytes, 0, bytes.Length);
                var identity = AssemblyName.GetAssemblyName(staged);
                if (identity.Name != "AccentHold" || identity.Version != Version)
                    throw new InvalidDataException("Unexpected program or version.");
                if (File.Exists(backup) && AssemblyName.GetAssemblyName(backup).Name != "AccentHold")
                    throw new IOException("An unrelated file occupies the backup path.");
                File.Replace(staged, path, backup);
            }
            finally { File.Delete(staged); }
        }
    }
}
