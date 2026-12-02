using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;
using System;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;

namespace Ipfs.Engine
{

    [TestClass]
    public class ConfigApiTest
    {
        const string apiAddress = "/ip4/127.0.0.1/tcp/";
        const string gatewayAddress = "/ip4/127.0.0.1/tcp/";

        [TestMethod]
        public async Task ShorterConfigSurvivesColdReopenWithConcurrentUpdates() {
            using var node = new TempNode();
            await node.Config.SetAsync("Example.Value", new string('x', 4096));
            await Task.WhenAll(node.Config.SetAsync("Example.Value", "short"), node.Config.SetAsync("Example.Keep", "retained"));

            var path = Path.Combine(node.Options.Repository.Folder, "config");
            using var stored = JsonDocument.Parse(await File.ReadAllTextAsync(path));
            Assert.AreEqual("short", stored.RootElement.GetProperty("Example").GetProperty("Value").GetString());
            using var reopened = new IpfsEngine(TestFixture.Passphrase.ToCharArray());
            reopened.Options.Repository.Folder = node.Options.Repository.Folder;
            Assert.AreEqual("retained", (string)await reopened.Config.GetAsync("Example.Keep"));
        }

        [TestMethod]
        public async Task Get_Entire_Config()
        {
            var ipfs = TestFixture.Ipfs;
            var config = await ipfs.Config.GetAsync();
            StringAssert.StartsWith(config["Addresses"]["API"].Value<string>(), apiAddress);
        }

        [TestMethod]
        public async Task Get_Scalar_Key_Value()
        {
            var ipfs = TestFixture.Ipfs;
            var api = await ipfs.Config.GetAsync("Addresses.API");
            StringAssert.StartsWith(api.Value<string>(), apiAddress);
        }

        [TestMethod]
        public async Task Get_Object_Key_Value()
        {
            var ipfs = TestFixture.Ipfs;
            var addresses = await ipfs.Config.GetAsync("Addresses");
            StringAssert.StartsWith(addresses["API"].Value<string>(), apiAddress);
            StringAssert.StartsWith(addresses["Gateway"].Value<string>(), gatewayAddress);
        }

        [TestMethod]
        public void Keys_are_Case_Sensitive()
        {
            var ipfs = TestFixture.Ipfs;
            var api = ipfs.Config.GetAsync("Addresses.API").Result;
            StringAssert.StartsWith(api.Value<string>(), apiAddress);

            ExceptionAssert.Throws<Exception>(() => { var x = ipfs.Config.GetAsync("Addresses.api").Result; });
        }

        [TestMethod]
        public async Task Set_String_Value()
        {
            const string key = "foo";
            const string value = "foobar";
            var ipfs = TestFixture.Ipfs;
            await ipfs.Config.SetAsync(key, value);
            Assert.AreEqual(value, await ipfs.Config.GetAsync(key));
        }

        [TestMethod]
        public async Task Set_JSON_Value()
        {
            const string key = "API.HTTPHeaders.Access-Control-Allow-Origin";
            JToken value = JToken.Parse("['http://example.io']");
            var ipfs = TestFixture.Ipfs;
            await ipfs.Config.SetAsync(key, value);
            Assert.AreEqual("http://example.io", ipfs.Config.GetAsync(key).Result[0]);
        }

    }
}
