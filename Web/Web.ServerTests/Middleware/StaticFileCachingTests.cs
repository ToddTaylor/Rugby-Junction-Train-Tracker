using Web.Server.Middleware;

namespace Web.ServerTests.Middleware
{
    [TestClass]
    public class StaticFileCachingTests
    {
        private const string Forever = "public, max-age=31536000, immutable";

        [TestMethod]
        [DataRow("/assets/index-Ab12.js", "index-Ab12.js", Forever)]
        [DataRow("/docs/assets/js/main.12ab.js", "main.12ab.js", Forever)]
        [DataRow("/index.html", "index.html", "no-cache")]
        [DataRow("/railmap", "index.html", "no-cache")]
        [DataRow("/assets/removed-Ab12.js", "index.html", "no-cache", DisplayName = "The app's page served for a missing script")]
        [DataRow("/data/rail-lines.geojson", "rail-lines.geojson", "no-cache")]
        [DataRow("/favicon.ico", "favicon.ico", null)]
        public void CacheControlFor_KeepsOnlyFilesWhoseNameChangesWithTheirContent(string path, string fileName, string? expected)
        {
            Assert.AreEqual(expected, StaticFileCaching.CacheControlFor(path, fileName));
        }

        [TestMethod]
        [DataRow("/assets/index-Ab12.js", true)]
        [DataRow("/docs/assets/css/styles.css", true)]
        [DataRow("/data/rail-lines.geojson", true)]
        [DataRow("/api/v1/auth/session", false)]
        [DataRow("/hubs/notificationhub", false)]
        public void IsCompressed_LeavesOutTheApi(string path, bool expected)
        {
            Assert.AreEqual(expected, StaticFileCaching.IsCompressed(path));
        }
    }
}
