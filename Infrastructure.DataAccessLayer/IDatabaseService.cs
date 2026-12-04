namespace Infrastructure.DataAccessLayer
{
    public interface IDatabaseService
    {
        /// <summary>
        /// Executes the received SQL Query and returns a List of type T
        /// </summary>
        /// <typeparam name="T"></typeparam>
        /// <returns></returns>
        public List<T> ExecuteQuery<T>(string sqlQuery);

        /// <summary>
        /// Executes the received SQL Query and returns a List of type T
        /// </summary>
        /// <typeparam name="T"></typeparam>
        /// <returns></returns>
        public List<T> ExecuteQuery<T>(string sqlQuery, object param);

        /// <summary>
        /// Executes the received SQL Query on the given connection (see <see cref="DatabaseConnections"/>)
        /// and returns a List of type T. ExecuteQuery always uses Emilia_ML.
        /// </summary>
        public List<T> ExecuteQueryOn<T>(string connectionName, string sqlQuery, object? param = null);
    }
}
