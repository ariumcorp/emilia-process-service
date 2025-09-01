using Infrastructure.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Infrastructure.DataAccessLayer.Repositories.Interfaces
{
    public interface ISystemConfigurationRepository
    {
        public List<SystemConfiguration> GetPathImgProcessed();
    }
}
