using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

public class AgendaController : Controller
{
    private readonly string _cadenaSql;

    public AgendaController(IConfiguration configuration)
    {
        _cadenaSql = configuration.GetConnectionString("CadenaSQL");
    }

    // Pantalla 1: Muestra el Login para el personal de Studio 21
    [HttpGet]
    public IActionResult Login()
    {
        return View();
    }

    // Procesa las credenciales buscando directamente en SQL Server (Seguro para GitHub)
    [HttpPost]
    public IActionResult ValidarLogin(string usuario, string contrasena)
    {
        bool accesoConcedido = false;

        using (SqlConnection conexion = new SqlConnection(_cadenaSql))
        {
            string query = "SELECT COUNT(1) FROM UsuariosAdmin WHERE UsuarioLog = @Usuario AND ContraseñaHash = @Contrasena";

            using (SqlCommand comando = new SqlCommand(query, conexion))
            {
                comando.Parameters.AddWithValue("@Usuario", usuario);
                comando.Parameters.AddWithValue("@Contrasena", contrasena);

                conexion.Open();
                int resultado = Convert.ToInt32(comando.ExecuteScalar());

                if (resultado > 0)
                {
                    accesoConcedido = true;
                }
            }
        }

        if (accesoConcedido)
        {
            // Manda al personal administrativo a ver la tabla de citas
            return RedirectToAction("PanelAdmin");
        }
        else
        {
            return Content("<script>alert('❌ Credenciales incorrectas. Acceso denegado al personal de Studio 21.'); window.location.href='/Agenda/Login';</script>", "text/html; charset=utf-8");
        }
    }

    // Pantalla Administrativa: Muestra todas las citas cruzadas con los datos del cliente
    public IActionResult PanelAdmin()
    {
        var listaCitas = new List<dynamic>();

        using (SqlConnection conexion = new SqlConnection(_cadenaSql))
        {
            string query = @"SELECT c.IdCita, cl.NombreCompleto, cl.Telefono, 
                                    CONVERT(varchar, c.FechaCita, 103) as FechaCita, 
                                    c.HoraInicio, c.HoraFin, c.EstadoCita, 
                                    ISNULL(c.MetodoAnticipo, 'No especificado') as MetodoAnticipo
                             FROM Citas c
                             INNER JOIN Clientes cl ON c.IdCliente = cl.IdCliente
                             ORDER BY c.FechaCita ASC, c.IdCita DESC";

            using (SqlCommand comando = new SqlCommand(query, conexion))
            {
                conexion.Open();
                using (SqlDataReader lector = comando.ExecuteReader())
                {
                    while (lector.Read())
                    {
                        listaCitas.Add(new
                        {
                            IdCita = lector["IdCita"],
                            NombreCompleto = lector["NombreCompleto"],
                            Telefono = lector["Telefono"],
                            FechaCita = lector["FechaCita"],
                            HoraInicio = lector["HoraInicio"],
                            HoraFin = lector["HoraFin"],
                            EstadoCita = lector["EstadoCita"],
                            MetodoAnticipo = lector["MetodoAnticipo"]
                        });
                    }
                }
            }
        }

        return View(listaCitas);
    }

    // Pantalla 2: Muestra el Formulario de Registro (Entrada de clientes desde Facebook)
    public IActionResult Registrar()
    {
        return View();
    }

    // Procesa el formulario del cliente y lo manda a SQL Server
    [HttpPost]
    public IActionResult GuardarCliente(string nombreCompleto, string telefono, string correo)
    {
        using (SqlConnection conexion = new SqlConnection(_cadenaSql))
        {
            string query = "INSERT INTO Clientes (NombreCompleto, Telefono, CorreoElectronico) VALUES (@Nombre, @Telefono, @Correo); SELECT SCOPE_IDENTITY();";

            using (SqlCommand comando = new SqlCommand(query, conexion))
            {
                comando.Parameters.AddWithValue("@Nombre", nombreCompleto);
                comando.Parameters.AddWithValue("@Telefono", telefono);
                comando.Parameters.AddWithValue("@Correo", correo);

                conexion.Open();
                int idNuevoCliente = Convert.ToInt32(comando.ExecuteScalar());

                return RedirectToAction("Calendario", new { idCliente = idNuevoCliente });
            }
        }
    }

    // Pantalla 3: Muestra el Calendario de Horarios y Anticipo
    public IActionResult Calendario(int idCliente)
    {
        ViewBag.IdCliente = idCliente;
        return View();
    }

    // Guarda la Cita final calculando los 30 min y mostrando confirmación interactiva
    [HttpPost]
    public IActionResult GuardarCita(int idCliente, string fechaCita, string horaInicio, string metodoAnticipo)
    {
        string horaFin = "11:30 AM";

        if (horaInicio == "09:00 AM") horaFin = "09:30 AM";
        else if (horaInicio == "10:00 AM") horaFin = "10:30 AM";
        else if (horaInicio == "11:00 AM") horaFin = "11:30 AM";
        else if (horaInicio == "04:00 PM") horaFin = "04:30 PM";
        else if (horaInicio == "05:00 PM") horaFin = "05:30 PM";

        using (SqlConnection conexion = new SqlConnection(_cadenaSql))
        {
            string query = "INSERT INTO Citas (IdCliente, FechaCita, HoraInicio, HoraFin, EstadoCita, MetodoAnticipo) VALUES (@IdCliente, @Fecha, @Hora, @HoraFin, 'Pendiente de Pago', @Metodo)";

            using (SqlCommand comando = new SqlCommand(query, conexion))
            {
                comando.Parameters.AddWithValue("@IdCliente", idCliente);
                comando.Parameters.AddWithValue("@Fecha", fechaCita);
                comando.Parameters.AddWithValue("@Hora", horaInicio);
                comando.Parameters.AddWithValue("@HoraFin", horaFin);
                comando.Parameters.AddWithValue("@Metodo", metodoAnticipo);

                conexion.Open();
                comando.ExecuteNonQuery();
            }
        }

        string metodoLimpio = metodoAnticipo.Replace("Crédito", "Credito").Replace("Débito", "Debito").Replace("Depósito", "Deposito");

        string mensajeAlerta = "========================================\\n" +
                               "  🎄 ¡CITA AGENDADA CON ÉXITO! 🎄\\n" +
                               "========================================\\n\\n" +
                               $"Tu lugar ha sido reservado en SQL Server.\\n" +
                               $"Método de anticipo seleccionado: {metodoLimpio}.\\n\\n" +
                               "📢 IMPORTANTE PARA TU SESIÓN:\\n" +
                               "Recuerda presentarte 10 minutos antes de tu cita en Studio 21 para aprovechar al máximo tu set Navideño. ¡Te esperamos!";

        return Content($"<script>alert('{mensajeAlerta}'); window.location.href='/Agenda/Registrar';</script>", "text/html; charset=utf-8");
    }
}
