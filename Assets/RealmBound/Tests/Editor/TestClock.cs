using System;
using NUnit.Framework;
using RealmBound.Core.Sim;

namespace RealmBound.Tests
{
    /// <summary>
    /// Every test world starts at the same moment. A new realm's clock follows real time, and who is online (and so
    /// who competes for a rock or sells into a bid) depends on the hour and weekday, which made results depend on
    /// when the tests ran.
    /// </summary>
    [SetUpFixture]
    public class TestClock
    {
        [OneTimeSetUp]
        public void Pin() => WorldFactory.Clock = () => new DateTime(2026, 12, 6, 19, 41, 0, DateTimeKind.Utc);

        [OneTimeTearDown]
        public void Release() => WorldFactory.Clock = () => DateTime.UtcNow;
    }
}
