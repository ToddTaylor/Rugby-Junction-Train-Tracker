using Web.Server.DTOs;
using Web.Server.Entities;
using Web.Server.Providers;
using Web.Server.Repositories;

namespace Web.Server.Services
{
    public class UserSettingsService : IUserSettingsService
    {
        private readonly IUserSettingsRepository _repository;
        private readonly ITimeProvider _timeProvider;

        public UserSettingsService(IUserSettingsRepository repository, ITimeProvider timeProvider)
        {
            _repository = repository;
            _timeProvider = timeProvider;
        }

        public async Task<UserSettingsDTO> GetAsync(int userId)
        {
            return ToDto(await _repository.GetByUserIdAsync(userId) ?? new UserSettings());
        }

        public async Task<UserSettingsDTO> UpdateAsync(int userId, UserSettingsDTO changes)
        {
            var now = _timeProvider.UtcNow;
            var saved = await _repository.GetByUserIdAsync(userId);
            var settings = saved ?? new UserSettings { UserId = userId, CreatedAt = now };

            settings.TrainsBetweenBeaconsVisible = changes.TrainsBetweenBeaconsVisible ?? settings.TrainsBetweenBeaconsVisible;
            settings.TrainsBetweenBeaconsColor = changes.TrainsBetweenBeaconsColor ?? settings.TrainsBetweenBeaconsColor;
            settings.MilepostsVisible = changes.MilepostsVisible ?? settings.MilepostsVisible;
            settings.DefectDetectorsVisible = changes.DefectDetectorsVisible ?? settings.DefectDetectorsVisible;
            settings.SelectedRailroads = changes.SelectedRailroads ?? settings.SelectedRailroads;
            settings.MapTheme = changes.MapTheme ?? settings.MapTheme;
            settings.HourFormat = changes.HourFormat ?? settings.HourFormat;
            settings.LastUpdate = now;

            if (saved == null)
            {
                await _repository.AddAsync(settings);
            }
            else
            {
                await _repository.UpdateAsync(settings);
            }

            return ToDto(settings);
        }

        private static UserSettingsDTO ToDto(UserSettings settings) => new()
        {
            TrainsBetweenBeaconsVisible = settings.TrainsBetweenBeaconsVisible,
            TrainsBetweenBeaconsColor = settings.TrainsBetweenBeaconsColor,
            MilepostsVisible = settings.MilepostsVisible,
            DefectDetectorsVisible = settings.DefectDetectorsVisible,
            SelectedRailroads = settings.SelectedRailroads,
            MapTheme = settings.MapTheme,
            HourFormat = settings.HourFormat,
        };
    }
}
