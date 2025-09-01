using Infrastructure.DataAccessLayer.Repositories.Interfaces;
using Infrastructure.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Infrastructure.DataAccessLayer.Repositories.Implementations
{
    public class SystemConfigurationRepository : ISystemConfigurationRepository
    {
        private readonly IDatabaseService _databaseService;

        public SystemConfigurationRepository(IDatabaseService databaseService)
        {
            _databaseService = databaseService;
        }
        public List<SystemConfiguration> GetPathImgProcessed()
        {
            return _databaseService.ExecuteQuery<SystemConfiguration>("EXEC [Emilia].[GetPathImgProcessed]");
        }
    }
}
