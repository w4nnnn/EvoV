using EvoV.AI;
using Xunit;

namespace EvoV.Tests.AI
{
    public class NpcCarryFlagsTests
    {
        [Fact]
        public void CarrierAnimFlags_IsLoopUpperBodyOnlyAllowRotation()
        {
            Assert.Equal(49, NpcCarryAnimFlags.CarrierAnimFlags);
        }

        [Fact]
        public void CarriedAnimFlags_IsLoopAllowRotation()
        {
            Assert.Equal(33, NpcCarryAnimFlags.CarriedAnimFlags);
        }
    }
}
