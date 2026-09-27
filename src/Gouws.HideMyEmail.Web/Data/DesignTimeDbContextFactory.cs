using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Gouws.HideMyEmail.Web.Data;

/// <summary>Lets <c>dotnet ef</c> build the context without starting the web host.</summary>
public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<HideMyEmailDbContext>
{
	public HideMyEmailDbContext CreateDbContext(string[] args)
	{
		var options = new DbContextOptionsBuilder<HideMyEmailDbContext>()
			.UseSqlite("Data Source=hidemyemail.design.db")
			.Options;
		return new HideMyEmailDbContext(options);
	}
}
