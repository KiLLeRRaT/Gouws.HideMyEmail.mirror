namespace Gouws.HideMyEmail.Web.EmailRouting;

/// <summary>A domain the provider can route mail for.</summary>
public sealed record RoutingDomain(string Domain);

/// <summary>A forwarding target; only verified destinations receive mail.</summary>
public sealed record RoutingDestination(string Email, bool Verified);

/// <summary>A rule condition, e.g. <c>literal</c>/<c>to</c>/<c>a@b.c</c> or <c>all</c>.</summary>
public sealed record RoutingMatcher(string Type, string? Field, string? Value);

/// <summary>A rule action, e.g. <c>forward</c> to one or more addresses.</summary>
public sealed record RoutingAction(string Type, IReadOnlyList<string> Values);

/// <summary>A routing rule as the provider holds it.</summary>
public sealed record RoutingRule(
	string Id,
	string Domain,
	string? Name,
	bool Enabled,
	IReadOnlyList<RoutingMatcher> Matchers,
	IReadOnlyList<RoutingAction> Actions)
{
	/// <summary>
	/// True for a plain alias: exactly one <c>literal</c>/<c>to</c> matcher and exactly one
	/// <c>forward</c> action with a single destination.
	/// </summary>
	public bool TryGetSimpleForward(out string address, out string forwardTo)
	{
		address = forwardTo = string.Empty;
		if (Matchers.Count != 1 || Actions.Count != 1)
		{
			return false;
		}

		var matcher = Matchers[0];
		var action = Actions[0];
		if (!string.Equals(matcher.Type, "literal", StringComparison.OrdinalIgnoreCase)
			|| !string.Equals(matcher.Field, "to", StringComparison.OrdinalIgnoreCase)
			|| string.IsNullOrWhiteSpace(matcher.Value)
			|| !string.Equals(action.Type, "forward", StringComparison.OrdinalIgnoreCase)
			|| action.Values.Count != 1
			|| string.IsNullOrWhiteSpace(action.Values[0]))
		{
			return false;
		}

		address = matcher.Value.Trim();
		forwardTo = action.Values[0].Trim();
		return true;
	}

	/// <summary>Builds a plain literal-to-forward rule.</summary>
	public static RoutingRule SimpleForward(string id, string domain, string? name, bool enabled,
		string address, string forwardTo) => new(
			id,
			domain,
			name,
			enabled,
			[new RoutingMatcher("literal", "to", address)],
			[new RoutingAction("forward", [forwardTo])]);
}

/// <summary>Request to create a plain forwarding rule.</summary>
public sealed record CreateRoutingRule(
	string Domain,
	string Address,
	string ForwardTo,
	string? Name,
	bool Enabled);

/// <summary>Full replacement body for a plain forwarding rule.</summary>
public sealed record UpdateRoutingRule(
	string Address,
	string ForwardTo,
	string? Name,
	bool Enabled);
