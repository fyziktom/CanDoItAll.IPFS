using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Ipfs.CoreApi;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Ipfs.Engine.CoreApi {
    internal class ConfigApi(IpfsEngine ipfs) : IConfigApi {
        private static readonly JObject DefaultConfiguration = JObject.Parse(@"{
  ""Addresses"": {
    ""API"": ""/ip4/127.0.0.1/tcp/5001"",
    ""Gateway"": ""/ip4/127.0.0.1/tcp/8080"",
    ""Swarm"": [
      ""/ip4/0.0.0.0/tcp/4001"",
      ""/ip6/::/tcp/4001""
    ]
  },
}");

        private readonly SemaphoreSlim gate = new(1, 1);
        private JObject configuration;

        public async Task<JObject> GetAsync(CancellationToken cancel = default) {
            await gate.WaitAsync(cancel).ConfigureAwait(false);
            try {
                var current = await ReadLockedAsync(cancel).ConfigureAwait(false);
                return (JObject)current.DeepClone();
            } finally {
                gate.Release();
            }
        }

        public async Task<JToken> GetAsync(string key, CancellationToken cancel = default) {
            JToken current = await GetAsync(cancel).ConfigureAwait(false);
            foreach (var name in key.Split('.')) {
                current = current[name] ?? throw new KeyNotFoundException($"Configuration setting '{key}' does not exist.");
            }
            return current;
        }

        public async Task ReplaceAsync(JObject config) {
            ArgumentNullException.ThrowIfNull(config);
            await gate.WaitAsync().ConfigureAwait(false);
            try {
                await SaveLockedAsync((JObject)config.DeepClone(), CancellationToken.None).ConfigureAwait(false);
            } finally {
                gate.Release();
            }
        }

        public Task SetAsync(string key, string value, CancellationToken cancel = default) =>
            SetAsync(key, JToken.FromObject(value), cancel);

        public async Task SetAsync(string key, JToken value, CancellationToken cancel = default) {
            await gate.WaitAsync(cancel).ConfigureAwait(false);
            try {
                var current = await ReadLockedAsync(cancel).ConfigureAwait(false);
                var updated = (JObject)current.DeepClone();
                var owner = updated;
                var keys = key.Split('.');
                for (var index = 0; index < keys.Length - 1; index++) {
                    var name = keys[index];
                    if (owner[name] is not JObject child) {
                        child = new JObject();
                        owner[name] = child;
                    }
                    owner = child;
                }
                owner[keys[^1]] = value?.DeepClone();
                await SaveLockedAsync(updated, cancel).ConfigureAwait(false);
            } finally {
                gate.Release();
            }
        }

        private async Task<JObject> ReadLockedAsync(CancellationToken cancel) {
            if (configuration is not null) {
                return configuration;
            }
            var path = Path.Combine(ipfs.Options.Repository.ExistingFolder(), "config");
            if (!File.Exists(path)) {
                await SaveLockedAsync((JObject)DefaultConfiguration.DeepClone(), cancel).ConfigureAwait(false);
                return configuration;
            }
            using var stream = File.OpenText(path);
            using var reader = new JsonTextReader(stream);
            var loaded = await JObject.LoadAsync(reader, cancel).ConfigureAwait(false);
            if (await reader.ReadAsync(cancel).ConfigureAwait(false)) {
                throw new InvalidDataException($"Unexpected content after the IPFS configuration in '{path}'.");
            }
            return configuration = loaded;
        }

        private async Task SaveLockedAsync(JObject updated, CancellationToken cancel) {
            var path = Path.Combine(ipfs.Options.Repository.ExistingFolder(), "config");
            var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try {
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                using (var writer = new StreamWriter(stream))
                using (var json = new JsonTextWriter(writer) { Formatting = Formatting.Indented }) {
                    await updated.WriteToAsync(json, cancel).ConfigureAwait(false);
                }
                cancel.ThrowIfCancellationRequested();
                File.Move(temporary, path, overwrite: true);
                configuration = updated;
            } finally {
                File.Delete(temporary);
            }
        }
    }
}
