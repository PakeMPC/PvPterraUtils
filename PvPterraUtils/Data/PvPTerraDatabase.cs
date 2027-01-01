using Microsoft.Data.Sqlite;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using TShockAPI;
using PvPterraUtils.Utils;

namespace PvPterraUtils.Data
{
    /// <summary>
    /// Una baja pendiente de apuntar en el ranking.
    /// </summary>
    public struct KillEvent
    {
        /// <summary>
        /// Cuenta de quien mató.
        /// </summary>
        public string KillerAccount;
        /// <summary>
        /// Cuenta de quien murió.
        /// </summary>
        public string VictimAccount;
        /// <summary>
        /// Arena en la que pasó; vacía en el PvP Global.
        /// </summary>
        public string Region;
    }

    /// <summary>
    /// Ranking del PvP, en un archivo SQLite propio (PvPterraConfig/pvpterra.sqldb): apunta las
    /// bajas y devuelve los mejores para /pvpranking.
    /// </summary>
    /// <remarks>
    /// <para>
    /// La tabla PvPRankingV2 tiene una fila por cuenta y arena, con bajas, muertes y puntos. Cada
    /// baja da +1 punto a quien mata y -1 a quien muere, salvo que esa misma pareja ya haya
    /// puntuado en los últimos 5 minutos (anti-farm).
    /// </para>
    /// <para>
    /// El anti-farm se decide en el hilo del juego (<see cref="RegisterKill"/>), porque de él
    /// depende también el dinero de la baja. La escritura en el archivo la hace una tarea en
    /// segundo plano, con hasta medio segundo de retraso. Cada consulta abre su propia conexión.
    /// </para>
    /// <para>Nada borra filas: el ranking de una arena que se quita sigue en la tabla.</para>
    /// </remarks>
    public class PvPTerraDatabase
    {
        /// <summary>
        /// Tiempo durante el que una misma pareja (quien mata y quien muere) no vuelve a puntuar
        /// ni a cobrar.
        /// </summary>
        public static readonly TimeSpan FarmCooldown = TimeSpan.FromMinutes(5);

        /// <summary>
        /// Cadena de conexión con el archivo SQLite.
        /// </summary>
        private readonly string _connectionString;
        /// <summary>
        /// Bajas pendientes de apuntar. La llena el hilo del juego y la vacía la tarea en segundo
        /// plano; ConcurrentQueue admite los dos hilos a la vez.
        /// </summary>
        private readonly ConcurrentQueue<KillEvent> _killQueue = new ConcurrentQueue<KillEvent>();
        /// <summary>
        /// Anti-farm: cuándo puntuó por última vez cada pareja (quien mata, quien muere). Solo lo
        /// toca el hilo del juego. La clave es una tupla, así que dos parejas distintas no
        /// pueden coincidir aunque los nombres lleven '_'.
        /// </summary>
        private readonly Dictionary<(string Killer, string Victim), DateTime> _recentKills =
            new Dictionary<(string Killer, string Victim), DateTime>();
        /// <summary>
        /// Señal para parar la tarea en segundo plano al apagar.
        /// </summary>
        private readonly CancellationTokenSource _cts = new CancellationTokenSource();
        /// <summary>
        /// La tarea en segundo plano, para esperarla al apagar.
        /// </summary>
        private readonly Task _worker;

        /// <summary>
        /// Abre (o crea) la base de datos, crea la tabla si falta y arranca la tarea que procesa la
        /// cola de bajas.
        /// </summary>
        /// <remarks>
        /// Si el archivo no se puede abrir o crear, la excepción sale de aquí y de Initialize, y el
        /// servidor interrumpe el arranque.
        /// </remarks>
        public PvPTerraDatabase()
        {
            Directory.CreateDirectory(PvPTerraJson.ConfigDirectory);
            string dbPath = Path.Combine(PvPTerraJson.ConfigDirectory, "pvpterra.sqldb");
            _connectionString = new SqliteConnectionStringBuilder { DataSource = dbPath }.ToString();

            // Una fila por cuenta y arena: la clave primaria es la pareja (AccountName, Region).
            // En SQLite, VARCHAR(50) no limita la longitud del texto.
            using (var connection = Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = @"
                    CREATE TABLE IF NOT EXISTS PvPRankingV2 (
                        AccountName VARCHAR(50),
                        Region VARCHAR(50),
                        Kills INTEGER DEFAULT 0,
                        Deaths INTEGER DEFAULT 0,
                        Score INTEGER DEFAULT 0,
                        PRIMARY KEY (AccountName, Region)
                    );";
                command.ExecuteNonQuery();
            }

            // La cola se procesa en segundo plano hasta que Shutdown la pare.
            _worker = Task.Run(() => ProcessQueueAsync(_cts.Token));
        }

        /// <summary>
        /// Abre una conexión nueva con el archivo.
        /// </summary>
        private SqliteConnection Open()
        {
            var connection = new SqliteConnection(_connectionString);
            connection.Open();
            return connection;
        }

        /// <summary>
        /// Registra una baja, si cuenta: una misma pareja (quien mata y quien muere, en ese
        /// orden) cuenta como mucho una vez cada 5 minutos, en cualquier arena. Si cuenta, la deja
        /// en la cola para apuntarla en el ranking. Se llama desde el hilo del juego.
        /// </summary>
        /// <param name="killer">Cuenta de quien mató.</param>
        /// <param name="victim">Cuenta de quien murió.</param>
        /// <param name="region">Arena; vacía en el PvP Global.</param>
        /// <returns><c>true</c> si la baja cuenta (puntos y dinero); <c>false</c> si es
        /// farmeo.</returns>
        public bool RegisterKill(string killer, string victim, string region)
        {
            DateTime now = DateTime.UtcNow;

            // Las parejas caducadas se borran, para que el registro no crezca sin límite.
            foreach (var expired in _recentKills.Where(kv => now - kv.Value >= FarmCooldown).Select(kv => kv.Key).ToList())
                _recentKills.Remove(expired);

            var key = (killer, victim);
            if (_recentKills.ContainsKey(key)) return false;

            _recentKills[key] = now;
            _killQueue.Enqueue(new KillEvent { KillerAccount = killer, VictimAccount = victim, Region = region ?? string.Empty });
            return true;
        }

        /// <summary>
        /// Tarea en segundo plano: saca las bajas de la cola y las apunta en la tabla. Con la cola
        /// vacía espera medio segundo. Termina cuando se cancela el token.
        /// </summary>
        /// <param name="token">Señal de parada; la activa <see cref="Shutdown"/>.</param>
        private async Task ProcessQueueAsync(CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                if (_killQueue.TryDequeue(out var killEvent))
                {
                    WriteKill(killEvent);
                }
                else
                {
                    try
                    {
                        await Task.Delay(500, token);
                    }
                    catch (TaskCanceledException)
                    {
                        // El servidor se apaga: fin del bucle.
                        break;
                    }
                }
            }
        }

        /// <summary>
        /// Apunta una baja: +1 baja y +1 punto a quien mata, +1 muerte y -1 punto a quien muere.
        /// Las dos escrituras van en una transacción: o se hacen las dos, o ninguna.
        /// </summary>
        /// <param name="killEvent">La baja.</param>
        private void WriteKill(KillEvent killEvent)
        {
            try
            {
                using (var connection = Open())
                using (var transaction = connection.BeginTransaction())
                {
                    // INSERT ... ON CONFLICT crea la fila o, si ya existe (misma cuenta y arena),
                    // la actualiza. Los valores viajan aparte, como parámetros.
                    using (var command = connection.CreateCommand())
                    {
                        command.Transaction = transaction;
                        command.CommandText =
                            "INSERT INTO PvPRankingV2 (AccountName, Region, Kills, Score) VALUES ($account, $region, 1, 1) " +
                            "ON CONFLICT(AccountName, Region) DO UPDATE SET Kills = Kills + 1, Score = Score + 1";
                        command.Parameters.AddWithValue("$account", killEvent.KillerAccount);
                        command.Parameters.AddWithValue("$region", killEvent.Region);
                        command.ExecuteNonQuery();
                    }

                    // Los puntos de quien muere pueden quedar en negativo.
                    using (var command = connection.CreateCommand())
                    {
                        command.Transaction = transaction;
                        command.CommandText =
                            "INSERT INTO PvPRankingV2 (AccountName, Region, Deaths, Score) VALUES ($account, $region, 1, -1) " +
                            "ON CONFLICT(AccountName, Region) DO UPDATE SET Deaths = Deaths + 1, Score = Score - 1";
                        command.Parameters.AddWithValue("$account", killEvent.VictimAccount);
                        command.Parameters.AddWithValue("$region", killEvent.Region);
                        command.ExecuteNonQuery();
                    }

                    transaction.Commit();
                }
            }
            catch (Exception ex)
            {
                // Si falla, la baja se pierde (sin quedar a medias) y se avisa en la consola.
                TShock.Log.ConsoleError(PvPTerrai18n.GetString("Log_DbError", ex.Message));
            }
        }

        /// <summary>
        /// Lee los mejores del ranking, de mayor a menor puntuación, ya formateados para el chat:
        /// puesto, nombre, puntos, bajas (K) y muertes (D). Los tres primeros llevan un trofeo y
        /// un color propio.
        /// </summary>
        /// <param name="limit">Cuántos, como máximo.</param>
        /// <param name="region">
        /// Arena (nombre exacto, con sus mayúsculas), o vacío para el ranking global, que suma las
        /// arenas (y el PvP Global) de cada cuenta.
        /// </param>
        /// <returns>Una línea por jugador, del primero al último; vacía si no hay datos o la
        /// consulta falla (el error va a la consola).</returns>
        public List<string> GetTopPlayers(int limit, string region = "")
        {
            var topPlayers = new List<string>();
            try
            {
                using (var connection = Open())
                using (var command = connection.CreateCommand())
                {
                    if (string.IsNullOrEmpty(region))
                    {
                        // Global: por cuenta, la suma de sus puntos, bajas y muertes.
                        command.CommandText =
                            "SELECT AccountName, SUM(Score), SUM(Kills), SUM(Deaths) FROM PvPRankingV2 " +
                            "GROUP BY AccountName ORDER BY SUM(Score) DESC LIMIT $limit";
                    }
                    else
                    {
                        // Por arena: solo sus filas.
                        command.CommandText =
                            "SELECT AccountName, Score, Kills, Deaths FROM PvPRankingV2 " +
                            "WHERE Region = $region ORDER BY Score DESC LIMIT $limit";
                        command.Parameters.AddWithValue("$region", region);
                    }
                    command.Parameters.AddWithValue("$limit", limit);

                    using (var reader = command.ExecuteReader())
                    {
                        int rank = 1;
                        while (reader.Read())
                        {
                            string name = reader.GetString(0);
                            long score = reader.IsDBNull(1) ? 0 : reader.GetInt64(1);
                            long kills = reader.IsDBNull(2) ? 0 : reader.GetInt64(2);
                            long deaths = reader.IsDBNull(3) ? 0 : reader.GetInt64(3);

                            topPlayers.Add($"{FormatRank(rank, name)} | {score}pts (K:{kills} D:{deaths})");
                            rank++;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                TShock.Log.ConsoleError(PvPTerrai18n.GetString("Log_DbError", ex.Message));
            }
            return topPlayers;
        }

        /// <summary>
        /// Puesto y nombre con el estilo de cada puesto, con etiquetas del chat de Terraria:
        /// [c/90EE90:texto] colorea el texto e [i:4601] dibuja el icono de un objeto. El nombre se
        /// escapa: un ']' en él cerraría la etiqueta antes de tiempo.
        /// </summary>
        /// <param name="rank">Puesto, desde 1.</param>
        /// <param name="name">Nombre de la cuenta.</param>
        /// <returns>El principio de la línea del ranking.</returns>
        private static string FormatRank(int rank, string name)
        {
            switch (rank)
            {
                case 1:
                    // Primero: nombre con los colores del arcoíris y trofeo de oro de golf.
                    return "1. [i:4601]" + GetRainbowText(name);
                case 2:
                    // Segundo: morado claro y trofeo de plata.
                    return $"2. [i:4600][c/DDA0DD:{PvPTerraMisc.EscapeChatTag(name)}]";
                case 3:
                    // Tercero: verde claro y trofeo de bronce.
                    return $"3. [i:4599][c/90EE90:{PvPTerraMisc.EscapeChatTag(name)}]";
                default:
                    // Los demás: en blanco, con su número.
                    return $"{rank}. [c/FFFFFF:{PvPTerraMisc.EscapeChatTag(name)}]";
            }
        }

        /// <summary>
        /// Pone cada letra del texto de un color del arcoíris, con una etiqueta [c/...] por letra.
        /// </summary>
        /// <param name="text">Texto.</param>
        /// <returns>El texto con sus etiquetas de color, para el chat.</returns>
        private static string GetRainbowText(string text)
        {
            // Rojo, naranja, amarillo, verde, azul, añil y violeta.
            string[] hexColors = { "FF0000", "FF7F00", "FFFF00", "00FF00", "0000FF", "4B0082", "9400D3" };
            var result = new System.Text.StringBuilder();
            for (int i = 0; i < text.Length; i++)
            {
                // Los espacios van sin etiqueta. El color depende de la posición, así que un
                // espacio también hace avanzar el color.
                if (text[i] == ' ') { result.Append(' '); continue; }
                result.Append($"[c/{hexColors[i % hexColors.Length]}:{PvPTerraMisc.EscapeChatTag(text[i].ToString())}]");
            }
            return result.ToString();
        }

        /// <summary>
        /// Para la tarea en segundo plano y apunta las bajas que quedaban en la cola.
        /// PvPterraCore la llama al descargar el plugin, cuando se apaga el servidor.
        /// </summary>
        public void Shutdown()
        {
            _cts.Cancel();
            try
            {
                // Espera a que la tarea termine la baja que estuviera escribiendo.
                _worker.Wait(TimeSpan.FromSeconds(5));
            }
            catch (AggregateException)
            {
                // La tarea terminó con un error: ya se escribió en la consola.
            }

            // Lo que quede en la cola se escribe ahora, en este hilo.
            while (_killQueue.TryDequeue(out var killEvent))
                WriteKill(killEvent);
        }
    }
}