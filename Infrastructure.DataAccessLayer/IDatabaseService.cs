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
    }
}
