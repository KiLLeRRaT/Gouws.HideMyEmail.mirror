import type { AliasDto, DestinationDto, ProviderDto, UserDto, VersionDto } from "../models/api";

export const devVersion: VersionDto = {
	version: "1.0.0",
	informationalVersion: "1.0.0+Branch.master.Sha.abc",
	environment: "Development",
	isProduction: false
};

export const adminUser: UserDto = {
	id: "u-admin",
	email: "admin@example.test",
	displayName: "Ada Admin",
	roles: ["Admin"],
	isAdmin: true,
	createdUtc: "2026-01-01T00:00:00Z",
	aliasCount: 2,
	defaultForwardTo: null
};

export const normalUser: UserDto = {
	id: "u-bob",
	email: "bob@example.test",
	displayName: "Bob",
	roles: ["User"],
	isAdmin: false,
	createdUtc: "2026-02-01T00:00:00Z",
	aliasCount: 0,
	defaultForwardTo: null
};

export const providers: ProviderDto[] = [
	{ key: "Fake", domains: [{ domain: "example.test" }, { domain: "mail.test" }] }
];

export const destinations: DestinationDto[] = [
	{ email: "admin@example.test", verified: true },
	{ email: "pending@example.test", verified: false }
];

let nextId = 1;
export function makeAlias(overrides: Partial<AliasDto> = {}): AliasDto {
	const id = overrides.id ?? nextId++;
	const localPart = overrides.localPart ?? `alias${id}`;
	const domain = overrides.domain ?? "example.test";
	return {
		id,
		address: `${localPart}@${domain}`,
		localPart,
		domain,
		forwardTo: "admin@example.test",
		label: null,
		note: null,
		isEnabled: true,
		provider: "Fake",
		providerRuleId: `rule-${id}`,
		source: "Created",
		isMissingAtProvider: false,
		ownerId: adminUser.id,
		ownerEmail: adminUser.email,
		createdUtc: "2026-09-01T10:00:00Z",
		updatedUtc: "2026-09-01T10:00:00Z",
		lastSyncedUtc: null,
		...overrides
	};
}
