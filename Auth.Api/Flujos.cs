public class Flujos(IHttpClientFactory factory, ILogger<Flujos> logger)
{
    public Task<bool> Perfil(string id, string nombre) =>
        Enviar("Usuarios", "api/perfiles/interno", new { usuarioId = id, nombre });

    public Task<bool> Correo(string email, string tipo, string? enlace = null) =>
        Enviar("Notificaciones", "api/correos", new { destinatario = email, tipo, enlace });

    private async Task<bool> Enviar(string servicio, string ruta, object dto)
    {
        using var client = factory.CreateClient(servicio);
        try
        {
            using var respuesta = await client.PostAsJsonAsync(ruta, dto);
            if (respuesta.IsSuccessStatusCode) return true;
            logger.LogWarning("{Servicio} devolvió HTTP {Estado}.", servicio, (int)respuesta.StatusCode);
        }
        catch (OperationCanceledException)
        {
            logger.LogWarning("Se agotó el tiempo de espera de {Servicio}.", servicio);
        }
        catch (HttpRequestException)
        {
            logger.LogWarning("No se pudo contactar a {Servicio}.", servicio);
        }
        return false;
    }
}
