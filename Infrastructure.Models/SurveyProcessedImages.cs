using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Infrastructure.Models
{
    public class SurveyProcessedImages
    {
        public long Id { get; set; }
        public Guid SurveyProcessedGuid { get; set; }
        public string Base64Image { get; set; }

    }
}
