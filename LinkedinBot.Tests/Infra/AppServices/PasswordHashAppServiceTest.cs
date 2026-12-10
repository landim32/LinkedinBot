using LinkedinBot.Infra.Saas.AppServices;

namespace LinkedinBot.Tests.Infra.AppServices;

public class PasswordHashAppServiceTest
{
    private readonly PasswordHashAppService _sut = new();

    [Fact]
    public void Hash_ShouldNotContainThePassword()
    {
        var hash = _sut.Hash("s3cret-password");

        Assert.DoesNotContain("s3cret-password", hash);
    }

    [Fact]
    public void Hash_ShouldUseSalt()
    {
        Assert.NotEqual(_sut.Hash("same-password"), _sut.Hash("same-password"));
    }

    [Fact]
    public void Verify_ShouldAcceptTheRightPassword()
    {
        var hash = _sut.Hash("right-password");

        var (valid, needsRehash) = _sut.Verify(hash, "right-password");

        Assert.True(valid);
        Assert.False(needsRehash);
    }

    [Fact]
    public void Verify_ShouldRejectAWrongPassword()
    {
        var hash = _sut.Hash("right-password");

        var (valid, _) = _sut.Verify(hash, "wrong-password");

        Assert.False(valid);
    }
}
