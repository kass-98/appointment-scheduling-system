using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using System.Data;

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
                string query = @"SELECT HoraInicio,
                                        HoraFin,
                                        EstadoCita
                                 FROM Citas
                                 WHERE FechaCita = @Fecha
                                 ORDER BY HoraInicio ASC";

                using (SqlCommand comando = new SqlCommand(query, conexion))
                {
                    comando.Parameters.Add("@Fecha", SqlDbType.Date).Value =
                        fecha.ToDateTime(TimeOnly.MinValue);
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

        [HttpPost]
        public IActionResult CreateAppointment([FromBody] CreateAppointmentRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.ClientName) ||
                string.IsNullOrWhiteSpace(request.Phone) ||
                string.IsNullOrWhiteSpace(request.Email) ||
                string.IsNullOrWhiteSpace(request.PaymentMethod))
            {
                return BadRequest(new { message = "Client name, phone, email and payment method are required." });
            }

            if (!DateOnly.TryParse(request.Date, out var fecha))
            {
                return BadRequest(new { message = "Use date format yyyy-MM-dd." });
            }

            if (fecha < DateOnly.FromDateTime(DateTime.Today))
            {
                return BadRequest(new { message = "The appointment date cannot be in the past." });
            }

            var horariosPermitidos = new Dictionary<string, string>
            {
                ["09:00 AM"] = "09:30 AM",
                ["10:00 AM"] = "10:30 AM",
                ["11:00 AM"] = "11:30 AM",
                ["04:00 PM"] = "04:30 PM",
                ["05:00 PM"] = "05:30 PM"
            };

            if (!horariosPermitidos.TryGetValue(request.StartTime, out var horaFin))
            {
                return BadRequest(new { message = "Start time is not available." });
            }

            using (SqlConnection conexion = new SqlConnection(_cadenaSql))
            {
                conexion.Open();

                using (SqlTransaction transaccion = conexion.BeginTransaction())
                {
                    try
                    {
                        string queryOcupado = @"SELECT COUNT(1)
                                                FROM Citas WITH (UPDLOCK, HOLDLOCK)
                                                WHERE FechaCita = @Fecha
                                                  AND HoraInicio = @HoraInicio
                                                  AND EstadoCita <> 'Cancelada'";

                        using (SqlCommand comandoOcupado =
                               new SqlCommand(queryOcupado, conexion, transaccion))
                        {
                            comandoOcupado.Parameters.Add("@Fecha", SqlDbType.Date).Value =
                                fecha.ToDateTime(TimeOnly.MinValue);
                            comandoOcupado.Parameters.Add("@HoraInicio", SqlDbType.VarChar, 10).Value =
                                request.StartTime;

                            int citasExistentes = Convert.ToInt32(comandoOcupado.ExecuteScalar());

                            if (citasExistentes > 0)
                            {
                                transaccion.Rollback();
                                return Conflict(new { message = "That time is already booked." });
                            }
                        }

                        int idCliente;
                        string queryCliente = @"INSERT INTO Clientes
                                                    (NombreCompleto, Telefono, CorreoElectronico)
                                                VALUES (@Nombre, @Telefono, @Correo);
                                                SELECT SCOPE_IDENTITY();";

                        using (SqlCommand comandoCliente =
                               new SqlCommand(queryCliente, conexion, transaccion))
                        {
                            comandoCliente.Parameters.Add("@Nombre", SqlDbType.VarChar, 100).Value =
                                request.ClientName.Trim();
                            comandoCliente.Parameters.Add("@Telefono", SqlDbType.VarChar, 20).Value =
                                request.Phone.Trim();
                            comandoCliente.Parameters.Add("@Correo", SqlDbType.VarChar, 100).Value =
                                request.Email.Trim();

                            idCliente = Convert.ToInt32(comandoCliente.ExecuteScalar());
                        }

                        int idCita;
                        string queryCita = @"INSERT INTO Citas
                                                 (IdCliente, FechaCita, HoraInicio, HoraFin,
                                                  EstadoCita, MetodoAnticipo)
                                             VALUES (@IdCliente, @Fecha, @HoraInicio, @HoraFin,
                                                     'Pendiente de Pago', @Metodo);
                                             SELECT SCOPE_IDENTITY();";

                        using (SqlCommand comandoCita =
                               new SqlCommand(queryCita, conexion, transaccion))
                        {
                            comandoCita.Parameters.Add("@IdCliente", SqlDbType.Int).Value = idCliente;
                            comandoCita.Parameters.Add("@Fecha", SqlDbType.Date).Value =
                                fecha.ToDateTime(TimeOnly.MinValue);
                            comandoCita.Parameters.Add("@HoraInicio", SqlDbType.VarChar, 10).Value =
                                request.StartTime;
                            comandoCita.Parameters.Add("@HoraFin", SqlDbType.VarChar, 10).Value = horaFin;
                            comandoCita.Parameters.Add("@Metodo", SqlDbType.VarChar, 50).Value =
                                request.PaymentMethod.Trim();

                            idCita = Convert.ToInt32(comandoCita.ExecuteScalar());
                        }

                        transaccion.Commit();

                        return StatusCode(StatusCodes.Status201Created, new
                        {
                            appointmentId = idCita,
                            date = fecha.ToString("yyyy-MM-dd"),
                            startTime = request.StartTime,
                            endTime = horaFin,
                            status = "Pendiente de Pago"
                        });
                    }
                    catch
                    {
                        transaccion.Rollback();
                        throw;
                    }
                }
            }
        }
    }

    public class CreateAppointmentRequest
    {
        public string ClientName { get; set; } = string.Empty;
        public string Phone { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string Date { get; set; } = string.Empty;
        public string StartTime { get; set; } = string.Empty;
        public string PaymentMethod { get; set; } = string.Empty;
    }
}