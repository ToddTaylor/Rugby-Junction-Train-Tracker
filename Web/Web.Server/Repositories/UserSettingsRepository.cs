using Microsoft.EntityFrameworkCore;
using Web.Server.Data;
using Web.Server.Entities;

namespace Web.Server.Repositories
{
    public class UserSettingsRepository : IUserSettingsRepository
    {
        private readonly TelemetryDbContext _context;

        public UserSettingsRepository(TelemetryDbContext context)
        {
            _context = context;
        }

        public async Task<UserSettings?> GetByUserIdAsync(int userId)
        {
            return await _context.UserSettings.FirstOrDefaultAsync(s => s.UserId == userId);
        }

        public async Task AddAsync(UserSettings settings)
        {
            _context.UserSettings.Add(settings);
            await _context.SaveChangesAsync();
        }

        public async Task UpdateAsync(UserSettings settings)
        {
            _context.UserSettings.Update(settings);
            await _context.SaveChangesAsync();
        }
    }
}
