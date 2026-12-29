using Microsoft.EntityFrameworkCore;
using Web.Server.Data;
using Web.Server.Entities;
using Web.Server.Providers;

namespace Web.Server.Repositories
{
    public class ContributionRepository : IContributionRepository
    {
        private readonly TelemetryDbContext _context;
        private readonly ITimeProvider _timeProvider;

        public ContributionRepository(TelemetryDbContext context, ITimeProvider timeProvider)
        {
            _context = context;
            _timeProvider = timeProvider;
        }

        public async Task<List<Contribution>> GetAllAsync()
        {
            return await Query().ToListAsync();
        }

        public async Task<List<Contribution>> GetByUserIdAsync(int userId)
        {
            return await Query().Where(c => c.UserID == userId).ToListAsync();
        }

        public async Task<Contribution?> GetByIdAsync(int id)
        {
            return await Query().FirstOrDefaultAsync(c => c.ID == id);
        }

        public async Task<Contribution> AddAsync(Contribution contribution)
        {
            contribution.CreatedAt = _timeProvider.UtcNow;
            contribution.LastUpdate = contribution.CreatedAt;

            _context.Contributions.Add(contribution);
            await _context.SaveChangesAsync();

            return (await GetByIdAsync(contribution.ID))!;
        }

        public async Task<Contribution?> UpdateAsync(Contribution contribution)
        {
            var existing = await _context.Contributions.FirstOrDefaultAsync(c => c.ID == contribution.ID);
            if (existing == null)
            {
                return null;
            }

            existing.ContributorName = contribution.ContributorName;
            existing.Kind = contribution.Kind;
            existing.ReceivedOn = contribution.ReceivedOn;
            existing.EndedOn = contribution.EndedOn;
            existing.Amount = contribution.Amount;
            existing.PaymentMethod = contribution.PaymentMethod;
            existing.Description = contribution.Description;
            existing.BeaconID = contribution.BeaconID;
            existing.ExemptionReason = contribution.ExemptionReason;
            existing.AccessGrant = contribution.AccessGrant;
            existing.AccessUntil = contribution.AccessUntil;
            existing.Notes = contribution.Notes;
            existing.RecordedByUserID = contribution.RecordedByUserID;
            existing.LastUpdate = _timeProvider.UtcNow;

            await _context.SaveChangesAsync();
            _context.Entry(existing).State = EntityState.Detached;

            return await GetByIdAsync(existing.ID);
        }

        public async Task<bool> DeleteAsync(int id)
        {
            var contribution = await _context.Contributions.FindAsync(id);
            if (contribution == null)
            {
                return false;
            }

            _context.Contributions.Remove(contribution);
            await _context.SaveChangesAsync();
            return true;
        }

        private IQueryable<Contribution> Query()
        {
            return _context.Contributions
                .AsNoTracking()
                .Include(c => c.User)
                .Include(c => c.RecordedBy)
                .Include(c => c.Beacon)
                    .ThenInclude(b => b!.BeaconRailroads)
                .OrderByDescending(c => c.ReceivedOn)
                .ThenByDescending(c => c.ID);
        }
    }
}
