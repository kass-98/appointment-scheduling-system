using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

namespace Studio21Web.Controllers.Api
{
    [ApiController]
    [Route("api/[controller]")]
    public class AppointmentsController : ControllerBase
    {
        private readonly string _cadenaSql;

        public AppointmentsController(IConfiguration configuration)
        {
            _cadenaSql = configuration.GetConnectionString("CadenaSQL");
        }

        [HttpGet("health")]
        public IActionResult Health()
        {
            return Ok(new
            {
                status = "ok",
                service = "Appointment Scheduling API"
            });
        }

        [HttpGet("booked-times")]
        public IActionResult GetBookedTimes([FromQuery] string date)
        {
            if (!DateOnly.TryParse(date, out var fecha))
            {
                return BadRequest(new { message = "Use date format yyyy-MM-dd." });
            }

            var horarios = new List<object>();

            using (SqlConnection conexion = new SqlConnection(_cadenaSql))
            {
                string query = @"SELECT CONVERT(varchar, HoraInicio, 108) AS HoraInicio,
                                        CONVERT(varchar, HoraFin, 108) AS HoraFin,
                                        EstadoCita
                                 FROM Citas
                                 WHERE CONVERT(date, FechaCita) = @Fecha
                                 ORDER BY HoraInicio ASC";

                using (SqlCommand comando = new SqlCommand(query, conexion))
                {
                    comando.Parameters.AddWithValue("@Fecha", fecha.ToDateTime(TimeOnly.MinValue));
                    conexion.Open();

                    using (SqlDataReader lector = comando.ExecuteReader())
                    {
                        while (lector.Read())
                        {
                            horarios.Add(new
                            {
                                startTime = Convert.ToString(lector["HoraInicio"]),
                                endTime = Convert.ToString(lector["HoraFin"]),
                                status = Convert.ToString(lector["EstadoCita"])
                            });
                        }
                    }
                }
            }

            return Ok(new
            {
                date = fecha.ToString("yyyy-MM-dd"),
                bookedTimes = horarios
            });
        }
    }
}