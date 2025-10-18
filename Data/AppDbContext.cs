using Microsoft.EntityFrameworkCore;
using Aviato.Models;

namespace Aviato.Data
{
    public class AppDbContext : DbContext
    {
        public AppDbContext(DbContextOptions<AppDbContext> options)
            : base(options)
        {
        }

        public DbSet<SongRecord> SongRecords { get; set; }
    }
}
