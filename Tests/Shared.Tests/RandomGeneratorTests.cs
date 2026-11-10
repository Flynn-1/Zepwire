using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Linq;
using Zepwire.Shared.Helpers;

namespace Zepwire.Shared.Tests;

[TestClass]
public class RandomGeneratorTests
{
    [TestMethod]
    public void GenerateString_GeneratesExpectedLength()
    {
        var result = RandomGenerator.GenerateString(64);
        Assert.AreEqual(64, result.Length);
    }

    [TestMethod]
    public void GenerateAccessKey_Generates64CharacterKey()
    {
        var key = RandomGenerator.GenerateAccessKey();
        Assert.AreEqual(64, key.Length);
        Assert.IsTrue(key.All(char.IsLetterOrDigit));
    }
}

