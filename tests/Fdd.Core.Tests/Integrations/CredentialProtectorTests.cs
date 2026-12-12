using Fdd.Core.Security;

namespace Fdd.Core.Tests.Integrations;

public sealed class CredentialProtectorTests
{
    [Fact]
    public void Credentials_round_trip_and_never_appear_in_the_stored_value()
    {
        var protector = new CredentialProtector(FixedKey.Random());

        var stored = protector.Protect(new Credentials("sam", "s3cret-token"));

        Assert.StartsWith("v1:", stored);
        Assert.DoesNotContain("s3cret", stored);
        Assert.Equal(new Credentials("sam", "s3cret-token"), protector.Unprotect(stored));
    }

    [Fact]
    public void Each_encryption_uses_a_new_nonce()
    {
        var protector = new CredentialProtector(FixedKey.Random());
        var credentials = new Credentials(null, "token");

        Assert.NotEqual(protector.Protect(credentials), protector.Protect(credentials));
    }

    [Fact]
    public void Another_key_cannot_read_them_and_the_message_says_why_without_the_secret()
    {
        var stored = new CredentialProtector(FixedKey.Random()).Protect(new Credentials(null, "s3cret-token"));

        var error = Assert.Throws<CredentialException>(() => new CredentialProtector(FixedKey.Random()).Unprotect(stored));

        Assert.Contains(EnvironmentKeyProvider.Variable, error.Message);
        Assert.DoesNotContain("s3cret", error.Message);
    }

    [Fact]
    public void Tampered_values_are_refused()
    {
        var protector = new CredentialProtector(FixedKey.Random());
        var stored = protector.Protect(new Credentials(null, "token"));
        var bytes = Convert.FromBase64String(stored[3..]);
        bytes[^1] ^= 0xFF;

        Assert.Throws<CredentialException>(() => protector.Unprotect("v1:" + Convert.ToBase64String(bytes)));
        Assert.Throws<CredentialException>(() => protector.Unprotect("plain text"));
    }

    [Fact]
    public void Without_a_key_nothing_is_encrypted()
    {
        var protector = new CredentialProtector(new FixedKey(null));

        Assert.False(protector.IsConfigured);
        var error = Assert.Throws<CredentialException>(() => protector.Protect(new Credentials(null, "token")));
        Assert.Contains("fdd key", error.Message);
    }

    [Fact]
    public void New_keys_are_32_random_bytes()
    {
        var key = EnvironmentKeyProvider.NewKey();

        Assert.Equal(32, Convert.FromBase64String(key).Length);
        Assert.NotEqual(key, EnvironmentKeyProvider.NewKey());
    }
}
