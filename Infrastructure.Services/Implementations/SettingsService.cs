
using Infrastructure.Services.Interfaces;

namespace Infrastructure.Services.Implementations
{
    public class SettingsService : ISettingsService
    {
        public bool TaskInProcess { get; set; }        
    }
}
