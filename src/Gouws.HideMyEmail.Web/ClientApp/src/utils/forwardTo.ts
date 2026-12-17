import type { DestinationDto, UserDto } from "../models/api";

/**
 * The "Forward to" to preselect for a new alias: the owner's saved default, else their own email,
 * else the first verified destination. Returns the list's spelling (the select matches exactly),
 * or "" when nothing is verified.
 */
export function preselectForwardTo(
	destinations: DestinationDto[],
	owner: Pick<UserDto, "email" | "defaultForwardTo"> | undefined
): string {
	const verified = destinations.filter((d) => d.verified);
	const find = (email: string | null | undefined) =>
		email ? verified.find((d) => d.email.toLowerCase() === email.toLowerCase()) : undefined;
	return (find(owner?.defaultForwardTo) ?? find(owner?.email) ?? verified[0])?.email ?? "";
}
