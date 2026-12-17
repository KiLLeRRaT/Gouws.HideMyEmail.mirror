using Gouws.HideMyEmail.Web.Entities;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Gouws.HideMyEmail.Web.Data;

/// <summary>Identity stores plus the alias index, on SQLite.</summary>
public class HideMyEmailDbContext(DbContextOptions<HideMyEmailDbContext> options)
	: IdentityDbContext<AppUser>(options)
{
	public DbSet<EmailAlias> EmailAliases => Set<EmailAlias>();

	protected override void OnModelCreating(ModelBuilder builder)
	{
		base.OnModelCreating(builder);

		builder.Entity<AppUser>(user =>
		{
			user.Property(u => u.DisplayName).HasMaxLength(200);
			user.Property(u => u.DefaultForwardTo).HasMaxLength(256);
		});

		builder.Entity<EmailAlias>(alias =>
		{
			alias.ToTable("EmailAliases");
			alias.HasKey(a => a.Id);
			alias.Property(a => a.Address).HasMaxLength(320).IsRequired();
			alias.Property(a => a.LocalPart).HasMaxLength(64).IsRequired();
			alias.Property(a => a.Domain).HasMaxLength(253).IsRequired();
			alias.Property(a => a.ForwardTo).HasMaxLength(320).IsRequired();
			alias.Property(a => a.Label).HasMaxLength(256);
			alias.Property(a => a.Note).HasMaxLength(4000);
			alias.Property(a => a.Provider).HasMaxLength(64).IsRequired();
			alias.Property(a => a.ProviderRuleId).HasMaxLength(128).IsRequired();
			alias.Property(a => a.Source).HasConversion<string>().HasMaxLength(16);

			alias.HasIndex(a => a.Address).IsUnique();
			alias.HasIndex(a => new { a.Provider, a.ProviderRuleId }).IsUnique();
			alias.HasIndex(a => a.OwnerId);

			// Users cannot be deleted while they own aliases.
			alias.HasOne(a => a.Owner)
				.WithMany(u => u.Aliases)
				.HasForeignKey(a => a.OwnerId)
				.OnDelete(DeleteBehavior.Restrict);
		});
	}

	protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
	{
		// SQLite loses DateTimeKind; every DateTime in this model is UTC.
		configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
		configurationBuilder.Properties<DateTime?>().HaveConversion<NullableUtcDateTimeConverter>();
	}

	private sealed class UtcDateTimeConverter() : ValueConverter<DateTime, DateTime>(
		v => v.Kind == DateTimeKind.Utc ? v : v.ToUniversalTime(),
		v => DateTime.SpecifyKind(v, DateTimeKind.Utc));

	private sealed class NullableUtcDateTimeConverter() : ValueConverter<DateTime?, DateTime?>(
		v => v.HasValue ? (v.Value.Kind == DateTimeKind.Utc ? v : v.Value.ToUniversalTime()) : v,
		v => v.HasValue ? DateTime.SpecifyKind(v.Value, DateTimeKind.Utc) : v);
}
