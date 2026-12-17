using HyperVmware.EasyInstall.Answers;

namespace HyperVmware.EasyInstall.Tests;

/// <summary>
/// Tests for <see cref="ShaCrypt"/>. The expected values come from the specification and from "openssl passwd -6".
/// </summary>
public class ShaCryptTests
{
    /// <summary>
    /// Checks the hash against known values: short, long (more than 64 bytes) and non-ASCII passwords, and a salt longer than 16 characters.
    /// </summary>
    /// <param name="password">The password.</param>
    /// <param name="salt">The salt.</param>
    /// <param name="expected">The expected hash.</param>
    [Theory]
    [InlineData("Hello world!", "saltstring", "$6$saltstring$svn8UoSVapNtMuq1ukKS4tPQd8iKwSMHWjl/O817G3uBnIFNjnQJuesI68u4OTLiBFdcbYEdFCoEOfaS35inz1")]
    [InlineData("This is just a test", "saltstringsaltstring", "$6$saltstringsaltst$Lxw9Bc1VlEdTpS7aD9p320KYX4xOSumNxVtue4CsTqNt/7urwLG0QEqzb6Ar5osez5HxQDeeMAG2tGx/pjOys0")]
    [InlineData("pppppppppppppppppppppppppppppppppppppppppppppppppppppppppppppppppppppppppppppppppppppppppppppppppppp", "abcdefgh", "$6$abcdefgh$kpTLTt/vdfwQAAW51hVcdXw8nIOfbLIwdWN/FhBOXAzMRLsxtw20rZc6eI..ngQem.nNTtMks9wxwrLOEyWcR0")]
    [InlineData("pässwörd €", "Zx9", "$6$Zx9$Aoh3qQsVecUO2eNqdvc5ZKa4gGSmv3oYfgdu8Dbbs1E8m1siFCW85MIF60zdb.WttdxWvfc83tzrY.GoUxgXt1")]
    public void HashMatchesKnownValues(string password, string salt, string expected)
    {
        Assert.Equal(expected, ShaCrypt.Hash(password, salt));
    }

    /// <summary>
    /// Checks that a random salt has 16 characters of the crypt alphabet and changes each time.
    /// </summary>
    [Fact]
    public void RandomSaltIsNewEachTime()
    {
        string a = ShaCrypt.Hash("x");
        string b = ShaCrypt.Hash("x");
        Assert.NotEqual(a, b);
        string salt = a.Split('$')[2];
        Assert.Equal(16, salt.Length);
        Assert.Matches("^[./0-9A-Za-z]{16}$", salt);
    }
}
