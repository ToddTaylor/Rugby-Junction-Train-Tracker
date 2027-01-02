using Moq;
using Web.Server.Entities;
using Web.Server.Enums;
using Web.Server.Providers;
using Web.Server.Repositories;

namespace Web.ServerTests.Repositories
{
    [TestClass]
    public class SubdivisionRepositoryTests
    {
        [TestMethod]
        public async Task UpdateAsync_SavesTheTimetableDirection()
        {
            using var database = new SqliteTestDatabase();
            await database.AddBeaconsAsync("Rugby Jct");
            Assert.AreEqual(TimetableDirection.NorthSouth, database.Context.Set<Subdivision>().Single().TimetableDirection);

            await using (var context = database.NewContext())
            {
                await new SubdivisionRepository(context, Mock.Of<ITimeProvider>()).UpdateAsync(
                    new Subdivision { ID = 1, RailroadID = 1, Name = "Waukesha", TimetableDirection = TimetableDirection.EastWest });
            }

            await using var reloaded = database.NewContext();
            Assert.AreEqual(TimetableDirection.EastWest, reloaded.Set<Subdivision>().Single().TimetableDirection);
        }
    }
}
