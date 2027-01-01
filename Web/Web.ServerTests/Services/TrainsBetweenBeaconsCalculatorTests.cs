using Web.Server.DTOs;
using Web.Server.Entities;
using Web.Server.Enums;
using Web.Server.Services;

namespace Web.ServerTests.Services
{
    [TestClass]
    public class TrainsBetweenBeaconsCalculatorTests
    {
        private const int CnWaukeshaSub = 14;

        private static readonly DateTime Now = new(2027, 1, 1, 14, 20, 0, DateTimeKind.Utc);
        private static readonly Lazy<BeaconNeighborMap> Map = new(() => BeaconNeighborMap.Build(TestBeacons.All(), TrackNetwork.LoadAll()));

        private readonly List<MapPin> _mapPins = [];
        private readonly List<MapPinHistory> _histories = [];

        /// <summary>Adds a train with its stays at beacons, oldest first, each given in minutes ago.</summary>
        private MapPin AddTrain(int id, string source, int address, string? direction, params (string Beacon, double MinutesAgo)[] stays)
        {
            var rows = TestBeacons.All();
            int SubdivisionOf(string name) =>
                rows.First(r => r.Beacon!.Name == name && r.Subdivision.RailroadID == TestBeacons.Cn).SubdivisionID;

            foreach (var (beacon, minutesAgo) in stays)
            {
                _histories.Add(new MapPinHistory
                {
                    ID = _histories.Count + 1,
                    OriginalMapPinID = id,
                    BeaconID = TestBeacons.Id(beacon),
                    SubdivisionId = SubdivisionOf(beacon),
                    CreatedAt = Now.AddMinutes(-minutesAgo)
                });
            }

            var mapPin = new MapPin
            {
                ID = id,
                ShareCode = $"CODE{id:00}",
                BeaconID = TestBeacons.Id(stays[^1].Beacon),
                SubdivisionId = SubdivisionOf(stays[^1].Beacon),
                Direction = direction,
                Moving = true,
                LastUpdate = Now.AddMinutes(-stays[^1].MinutesAgo),
                Addresses = [new Address { AddressID = address, Source = source, DpuTrainID = source == SourceEnum.DPU ? address / 10 : null }]
            };
            _mapPins.Add(mapPin);
            return mapPin;
        }

        private List<TrainBetweenBeaconsDTO> Calculate() =>
            TrainsBetweenBeaconsCalculator.Calculate(_mapPins, _histories, TestBeacons.All(), Map.Value, Now);

        [TestMethod]
        public void ATrainGoneQuiet_IsOnItsWayToTheNextBeacon()
        {
            AddTrain(1, SourceEnum.HOT, 100, "N", ("Allenton", 29), ("Lomira", 9));

            var train = Calculate().Single();

            Assert.AreEqual(TrainBetweenBeaconsStatus.BetweenBeacons, train.Status);
            Assert.AreEqual("Lomira", train.BeaconName);
            Assert.AreEqual("CN", train.Railroad);
            Assert.AreEqual("CODE01", train.ShareCode);
            Assert.AreEqual("Fond du Lac", train.NextBeacons.Single().BeaconName);
            Assert.IsTrue(Map.Value.Segments.Any(s => s.ID == train.NextBeacons.Single().SegmentID));
        }

        [TestMethod]
        public void ATrainJustHeard_IsLeftOut()
        {
            AddTrain(1, SourceEnum.HOT, 100, "N", ("Allenton", 20), ("Lomira", 1));

            Assert.AreEqual(0, Calculate().Count);
        }

        [TestMethod]
        // Lomira to Fond du Lac is about 14 miles: 34 minutes at 25 mph, and 57 at 15 mph, so it is shown for 60.
        [DataRow(33, TrainBetweenBeaconsStatus.BetweenBeacons)]
        [DataRow(36, TrainBetweenBeaconsStatus.Overdue)]
        [DataRow(59, TrainBetweenBeaconsStatus.Overdue)]
        [DataRow(61, null)]
        public void ALateTrain_IsOverdueAndThenRemoved(double minutes, TrainBetweenBeaconsStatus? expected)
        {
            AddTrain(1, SourceEnum.HOT, 100, "N", ("Allenton", minutes + 20), ("Lomira", minutes));

            Assert.AreEqual(expected, Calculate().SingleOrDefault()?.Status);
        }

        [TestMethod]
        public void ALongGap_IsAllowedLongerThanAnHour()
        {
            // Oshkosh to Dale is about 27 miles: 108 minutes at 15 mph.
            AddTrain(1, SourceEnum.HOT, 100, "N", ("Fond du Lac", 130), ("Oshkosh", 100));

            Assert.AreEqual(TrainBetweenBeaconsStatus.Overdue, Calculate().Single().Status);
            Assert.IsTrue(TrainsBetweenBeaconsCalculator.GetLookback(Map.Value) > TimeSpan.FromMinutes(108));
        }

        [TestMethod]
        public void ATrainReportedStopped_IsOnItsWayLikeAnyOther_AndMarked()
        {
            AddTrain(1, SourceEnum.EOT, 100, "N", ("Allenton", 30), ("Lomira", 10)).Moving = false;

            var train = Calculate().Single();

            Assert.AreEqual(TrainBetweenBeaconsStatus.BetweenBeacons, train.Status);
            Assert.AreEqual("Fond du Lac", train.NextBeacons.Single().BeaconName);
            Assert.IsTrue(train.ReportedStopped);
        }

        [TestMethod]
        public void ATrainReportedStopped_WithNoDirection_StaysAtItsBeacon()
        {
            AddTrain(1, SourceEnum.EOT, 100, null, ("Lomira", 10)).Moving = false;

            var train = Calculate().Single();

            Assert.AreEqual(TrainBetweenBeaconsStatus.DirectionUnknown, train.Status);
            Assert.AreEqual(0, train.NextBeacons.Count);
            Assert.IsTrue(train.ReportedStopped);
        }

        [TestMethod]
        public void ATrainWithNoMovementReading_CountsAsMoving()
        {
            AddTrain(1, SourceEnum.DPU, 100, "N", ("Allenton", 30), ("Lomira", 10)).Moving = null;

            var train = Calculate().Single();

            Assert.AreEqual(TrainBetweenBeaconsStatus.BetweenBeacons, train.Status);
            Assert.IsFalse(train.ReportedStopped);
        }

        [TestMethod]
        public void ATrainHeardAtOneBeaconOnly_HasNoDirection()
        {
            AddTrain(1, SourceEnum.HOT, 100, null, ("Lomira", 10));

            Assert.AreEqual(TrainBetweenBeaconsStatus.DirectionUnknown, Calculate().Single().Status);
        }

        [TestMethod]
        public void ATrainWhoseDirectionWasCleared_HasNoDirection_DespiteItsPreviousBeacon()
        {
            AddTrain(1, SourceEnum.HOT, 100, null, ("Allenton", 500), ("Lomira", 10));

            Assert.AreEqual(TrainBetweenBeaconsStatus.DirectionUnknown, Calculate().Single().Status);
        }

        [TestMethod]
        public void ATrainAtARailroadsOnlyBeacon_IsNotMarked()
        {
            _mapPins.Add(new MapPin
            {
                ID = 1, BeaconID = TestBeacons.Id("Sussex"), SubdivisionId = 41, Moving = true, LastUpdate = Now.AddMinutes(-10)
            });

            Assert.AreEqual(0, Calculate().Count);
        }

        [TestMethod]
        public void PastAJunction_BothWaysAreGiven()
        {
            AddTrain(1, SourceEnum.HOT, 100, "NW", ("Amherst", 50), ("Junction City", 10));

            CollectionAssert.AreEquivalent(
                new[] { "Hewitt", "Mosinee" }, Calculate().Single().NextBeacons.Select(n => n.BeaconName).ToList());
        }

        [TestMethod]
        public void PastTheLastBeacon_TheTrackAheadIsGiven_ForAShortTime()
        {
            var mapPin = AddTrain(1, SourceEnum.HOT, 100, "N", ("Junction City", 40), ("Mosinee", 10));

            var train = Calculate().Single();
            Assert.AreEqual(TrainBetweenBeaconsStatus.PastLastBeacon, train.Status);
            Assert.IsTrue(train.AheadPath!.Count > 1);

            mapPin.LastUpdate = Now.AddMinutes(-30);
            Assert.AreEqual(0, Calculate().Count);
        }

        [TestMethod]
        public void APinAtADisabledBeacon_IsLeftOut()
        {
            AddTrain(1, SourceEnum.HOT, 100, "N", ("Allenton", 29), ("Lomira", 9));
            var enabled = TestBeacons.All().Where(b => b.Beacon!.Name != "Lomira").ToList();

            Assert.AreEqual(0, TrainsBetweenBeaconsCalculator.Calculate(_mapPins, _histories, enabled, Map.Value, Now).Count);
        }

        [TestMethod]
        public void ANewPinAtTheNextBeacon_ThatCanBeTheSameTrain_RemovesIt()
        {
            AddTrain(1, SourceEnum.HOT, 100, "N", ("Allenton", 50), ("Lomira", 30));
            AddTrain(2, SourceEnum.DPU, 2000, null, ("Fond du Lac", 1));

            Assert.AreEqual(0, Calculate().Count);
        }

        [TestMethod]
        public void ANewPinWithAnotherTrainsAddress_DoesNotRemoveIt()
        {
            AddTrain(1, SourceEnum.HOT, 100, "N", ("Allenton", 50), ("Lomira", 30));
            AddTrain(2, SourceEnum.HOT, 200, null, ("Fond du Lac", 1));

            Assert.AreEqual(1, Calculate().Single().MapPinID);
        }

        [TestMethod]
        public void ANewPinTooSoonToBeTheTrain_DoesNotRemoveIt()
        {
            // 14 miles less 7 for radio range and train length is at least 8 minutes at 50 mph.
            AddTrain(1, SourceEnum.HOT, 100, "N", ("Allenton", 26), ("Lomira", 6));
            AddTrain(2, SourceEnum.DPU, 2000, null, ("Fond du Lac", 1));
            Assert.AreEqual(1, Calculate().Single().MapPinID);

            // Started before the train was last heard.
            _mapPins.Clear();
            _histories.Clear();
            AddTrain(1, SourceEnum.HOT, 100, "N", ("Allenton", 26), ("Lomira", 6));
            var early = AddTrain(2, SourceEnum.DPU, 2000, null, ("Fond du Lac", 20));
            early.LastUpdate = Now.AddMinutes(-1);
            Assert.AreEqual(1, Calculate().Single().MapPinID);
        }

        [TestMethod]
        public void ANewPin_RemovesOnlyTheTrainThatHasWaitedLongest()
        {
            AddTrain(1, SourceEnum.HOT, 100, "N", ("Allenton", 40), ("Lomira", 20));
            AddTrain(2, SourceEnum.HOT, 200, "N", ("Allenton", 55), ("Lomira", 33));
            AddTrain(3, SourceEnum.DPU, 3000, null, ("Fond du Lac", 1));

            Assert.AreEqual(1, Calculate().Single().MapPinID);
        }

        [TestMethod]
        public void APinThatCameFromTheOtherSide_DoesNotRemoveIt()
        {
            AddTrain(1, SourceEnum.HOT, 100, "N", ("Allenton", 75), ("Lomira", 55));
            // First heard at Fond du Lac, then at Lomira: it met the northbound train on the way.
            AddTrain(2, SourceEnum.DPU, 2000, "S", ("Fond du Lac", 30), ("Lomira", 1));

            Assert.AreEqual(1, Calculate().Single().MapPinID);
        }
    }
}
