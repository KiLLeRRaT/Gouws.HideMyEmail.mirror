using FluentAssertions;
using Gouws.HideMyEmail.Web.Services;

namespace Gouws.HideMyEmail.Web.Tests.Services;

public sealed class ForwardToPolicyTests
{
	[Theory]
	[InlineData("casey@d.test", "casey@d.test")]
	[InlineData("casey@d.test", "CASEY@D.Test")]
	[InlineData("casey@d.test", "casey+x@d.test")]
	[InlineData("casey@d.test", "Casey+CfRouting@D.TEST")]
	[InlineData("Casey@D.test", "casey+a+b@d.test")]
	[InlineData("casey+x@d.test", "casey+x@d.test")]
	[InlineData("casey+x@d.test", "casey+x+y@d.test")]
	public void OwnAddress_IsPermitted(string login, string candidate)
	{
		ForwardToPolicy.IsOwnAddress(login, candidate).Should().BeTrue();
		ForwardToPolicy.IsPermitted(isAdmin: false, login, candidate).Should().BeTrue();
	}

	[Theory]
	[InlineData("casey+x@d.test", "casey@d.test")]
	[InlineData("casey+x@d.test", "casey+y@d.test")]
	[InlineData("casey@d.test", "caseyb@d.test")]
	[InlineData("casey@d.test", "caseyb+x@d.test")]
	[InlineData("casey@d.test", "bob+casey@d.test")]
	[InlineData("casey@d.test", "casey@other.test")]
	[InlineData("casey@d.test", "casey+x@other.test")]
	[InlineData("casey@d.test", "casey+x@sub.d.test")]
	[InlineData("casey@d.test", "casey+x@d.test.evil")]
	[InlineData("casey@d.test", "casey+x@d.test@evil.test")]
	[InlineData("casey@d.test", "casey+@d.test")]
	[InlineData("casey@d.test", "casey+x")]
	[InlineData("casey@d.test", "+x@d.test")]
	[InlineData("casey@d.test", "@d.test")]
	[InlineData("casey@d.test", "")]
	[InlineData("@d.test", "+x@d.test")]
	[InlineData("casey", "casey+x")]
	[InlineData("", "")]
	[InlineData(null, "casey@d.test")]
	public void OtherAddress_IsDeniedUnlessAdmin(string? login, string candidate)
	{
		ForwardToPolicy.IsOwnAddress(login, candidate).Should().BeFalse();
		ForwardToPolicy.IsPermitted(isAdmin: false, login, candidate).Should().BeFalse();
		ForwardToPolicy.IsPermitted(isAdmin: true, login, candidate).Should().BeTrue();
	}
}
