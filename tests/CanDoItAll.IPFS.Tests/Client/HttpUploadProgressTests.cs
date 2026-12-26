#nullable enable

using System;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;

namespace Ipfs.Engine.ClientTests;

[TestClass]
public sealed class HttpUploadProgressTests {
    [TestMethod]
    [DataRow("", false)]
    [DataRow("&progress=true", false)]
    [DataRow("&progress=false", false)]
    [DataRow("", true)]
    [DataRow("&progress=true", true)]
    [DataRow("&progress=false", true)]
    public async Task Upload_finishes_progress_before_the_final_result(string progressQuery, bool directory) {
        await using var host = await TestIpfsHttpHost.StartAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        byte[] content = Enumerable.Range(0, 8193).Select(value => (byte)(value % 251)).ToArray();

        for (int attempt = 0; attempt < 3; attempt++) {
            using var upload = new MultipartFormDataContent();
            upload.Add(new ByteArrayContent(content), "file", directory ? "nested/first.bin" : "first.bin");
            if (directory) {
                upload.Add(new ByteArrayContent(content), "file", "second.bin");
                upload.Add(new StringContent("synthetic"), "root-name");
            }

            using var response = await host.HttpClient.PostAsync("api/v0/add?chunker=size-1024" + progressQuery, upload, timeout.Token);
            response.EnsureSuccessStatusCode();
            string json = await response.Content.ReadAsStringAsync(timeout.Token);
            JObject[] records = json.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(JObject.Parse).ToArray();
            Assert.IsGreaterThanOrEqualTo(1, records.Length);
            JObject result = records[^1];
            Assert.IsFalse(string.IsNullOrWhiteSpace(result.Value<string>("Hash")), "The final record must contain the CID.");
            Assert.IsNull(result["Bytes"], "Progress must finish before the final result.");
            Assert.AreEqual(1, records.Count(record => record["Hash"] is not null));

            if (progressQuery == "&progress=false") {
                Assert.HasCount(1, records);
            } else {
                JObject[] progress = records[..^1];
                Assert.IsGreaterThanOrEqualTo(directory ? 18 : 9, progress.Length);
                Assert.IsTrue(progress.All(record => record["Bytes"] is not null && record["Hash"] is null));
                Assert.AreEqual(directory ? 2 : 1, progress.Count(record => record.Value<ulong>("Bytes") == (ulong)content.Length));
            }

            string[] suffixes = directory ? ["/nested/first.bin", "/second.bin"] : [string.Empty];
            foreach (var suffix in suffixes) {
                var path = result.Value<string>("Hash")! + suffix;
                using var download = await host.HttpClient.GetAsync("api/v0/cat?arg=" + Uri.EscapeDataString(path), timeout.Token);
                download.EnsureSuccessStatusCode();
                CollectionAssert.AreEqual(content, await download.Content.ReadAsByteArrayAsync(timeout.Token));
            }

            using var health = await host.HttpClient.GetAsync("api/v0/version", timeout.Token);
            health.EnsureSuccessStatusCode();
        }
    }
}
