using Microsoft.Data.SqlClient;
using Dapper;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;


namespace Infrastructure.DataAccessLayer
{
    public class DatabaseService : IDatabaseService
    {
        #region Properties

        private IConfiguration _configuration;
        //private readonly ISettingsService _settingsService;

        #endregion

        #region Constructor

        public DatabaseService(IConfiguration configuration)//, ISettingsService settingsService)
        {
            _configuration = configuration;
            //_settingsService = settingsService;
        }

        #endregion

        #region Methods

        private SqlConnection OpenDbConnection(string connectionName = DatabaseConnections.EmiliaML)
        {
            var connectionString = _configuration.GetConnectionString(connectionName);
            if (string.IsNullOrEmpty(connectionString))
            {
                throw new Exception($"Database Connection String '{connectionName}' not configured, please verify and try again.");
            }

            return new SqlConnection(connectionString);
        }

        /// <summary>
        /// Executes the received SQL Query on the given connection (see <see cref="DatabaseConnections"/>)
        /// and returns a List of type T
        /// </summary>
        public List<T> ExecuteQueryOn<T>(string connectionName, string sqlQuery, object? param = null)
        {
            using var connection = OpenDbConnection(connectionName);
            connection.Open();

            return connection.Query<T>(sqlQuery, param).ToList();
        }

        /// <summary>
        /// Executes the received SQL Query and returns a List of type T
        /// </summary>
        /// <typeparam name="T"></typeparam>
        /// <returns></returns>
        public List<T> ExecuteQuery<T>(string sqlQuery)
        {
            using var connection = OpenDbConnection();
            connection.Open();

            return connection.Query<T>(sqlQuery).ToList();
        }

        /// <summary>
        /// Executes the received SQL Query and returns a List of type T
        /// </summary>
        /// <typeparam name="T"></typeparam>
        /// <returns></returns>
        public List<T> ExecuteQuery<T>(string sqlQuery, object param)
        {
            using var connection = OpenDbConnection();
            connection.Open();

            return connection.Query<T>(sqlQuery, param).ToList();
        }


        #endregion
    }
}
