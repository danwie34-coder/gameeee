using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;

namespace MafiaLife
{
    public sealed class PlayerOptions
    {
        public bool Sound { get; set; } = true;
        public bool Easy { get; set; }
        public bool Fast { get; set; }
    }

    public sealed class RecordRow
    {
        public string Login = "";
        public int Score;
        public string Ending = "";
    }

    // ===================== ЛОКАЛЬНОЕ ХРАНИЛИЩЕ: ИГРОКИ, СОХРАНЕНИЯ, РЕКОРДЫ =====================
    // Всё лежит в одном JSON-файле: %AppData%\MafiaLife\data.json
    public static class Db
    {
        private const int Iterations = 100_000;

        private sealed class PlayerData
        {
            public string Login { get; set; } = "";
            public byte[] PasswordHash { get; set; } = Array.Empty<byte>();
            public byte[] Salt { get; set; } = Array.Empty<byte>();
            public string? SaveJson { get; set; }
            public PlayerOptions Options { get; set; } = new PlayerOptions();
        }

        private sealed class RecordData
        {
            public string Login { get; set; } = "";
            public int Score { get; set; }
            public string Ending { get; set; } = "";
        }

        private sealed class Store
        {
            public List<PlayerData> Players { get; set; } = new List<PlayerData>();
            public List<RecordData> Records { get; set; } = new List<RecordData>();
        }

        private static readonly string FilePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MafiaLife", "data.json");

        private static Store data = new Store();

        public static int PlayerId { get; private set; }
        public static string Login { get; private set; } = "";
        public static Action<string>? OnError;

        private static bool IsIoError(Exception ex) =>
            ex is IOException || ex is UnauthorizedAccessException || ex is JsonException;

        private static PlayerData? Me => PlayerId == 0 ? null : data.Players.FirstOrDefault(p => p.Login == Login);

        private static void Persist()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            string tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(data));
            File.Move(tmp, FilePath, true);
        }

        // Любая ошибка файла сообщается игроку, а игра не падает
        private static T Guard<T>(Func<T> action, T fallback)
        {
            try { return action(); }
            catch (Exception ex) when (IsIoError(ex))
            {
                OnError?.Invoke(ex.Message);
                return fallback;
            }
        }

        // Загружает данные, если файл уже есть
        public static bool Init(out string error)
        {
            error = "";
            try
            {
                data = File.Exists(FilePath)
                    ? JsonSerializer.Deserialize<Store>(File.ReadAllText(FilePath)) ?? new Store()
                    : new Store();
                return true;
            }
            catch (Exception ex) when (IsIoError(ex))
            {
                error = ex.Message;
                return false;
            }
        }

        // ---------- аккаунты ----------
        // Пароль не хранится: только соль и хеш
        private static byte[] Hash(string password, byte[] salt) =>
            Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, 32);

        public static void SignOut()
        {
            PlayerId = 0;
            Login = "";
        }

        // Возвращает текст ошибки или null, если всё хорошо
        public static string? Register(string login, string password)
        {
            if (login.Length < 3 || login.Length > 20) return "Логин: от 3 до 20 символов.";
            foreach (char c in login)
                if (!char.IsLetterOrDigit(c) && c != '_') return "В логине можно только буквы, цифры и _.";
            if (password.Length < 6) return "Пароль: минимум 6 символов.";

            if (data.Players.Any(p => string.Equals(p.Login, login, StringComparison.OrdinalIgnoreCase)))
                return "Такой логин уже занят.";

            try
            {
                byte[] salt = RandomNumberGenerator.GetBytes(16);
                data.Players.Add(new PlayerData { Login = login, Salt = salt, PasswordHash = Hash(password, salt) });
                Persist();
                PlayerId = data.Players.Count;
                Login = login;
                return null;
            }
            catch (Exception ex) when (IsIoError(ex))
            {
                data.Players.RemoveAll(p => p.Login == login);
                return "Ошибка сохранения: " + ex.Message;
            }
        }

        public static string? SignIn(string login, string password)
        {
            PlayerData? p = data.Players.FirstOrDefault(x => string.Equals(x.Login, login, StringComparison.OrdinalIgnoreCase));
            if (p == null || !CryptographicOperations.FixedTimeEquals(p.PasswordHash, Hash(password, p.Salt)))
                return "Неверный логин или пароль.";
            PlayerId = data.Players.IndexOf(p) + 1;
            Login = p.Login;
            return null;
        }

        // ---------- настройки ----------
        public static PlayerOptions LoadOptions()
        {
            PlayerOptions o = Me?.Options ?? new PlayerOptions();
            return new PlayerOptions { Sound = o.Sound, Easy = o.Easy, Fast = o.Fast };
        }

        public static void SaveOptions(PlayerOptions o) => Guard(() =>
        {
            PlayerData? p = Me;
            if (p == null) return false;
            p.Options = new PlayerOptions { Sound = o.Sound, Easy = o.Easy, Fast = o.Fast };
            Persist();
            return true;
        }, false);

        // ---------- сохранения ----------
        public static bool HasSave() => Me?.SaveJson != null;

        public static void SaveGame(GameState state) => Guard(() =>
        {
            PlayerData? p = Me;
            if (p == null) return false;
            p.SaveJson = JsonSerializer.Serialize(state);
            Persist();
            return true;
        }, false);

        public static GameState? LoadGame()
        {
            string? json = Me?.SaveJson;
            if (json == null) return null;
            try
            {
                GameState? s = JsonSerializer.Deserialize<GameState>(json);
                bool valid = s != null && s.Clues != null && s.Flags != null &&
                             s.Chapter >= 0 && s.Chapter < Story.Chapters.Length;
                return valid ? s : null;
            }
            catch (JsonException)
            {
                return null;
            }
        }

        public static void DeleteSave() => Guard(() =>
        {
            PlayerData? p = Me;
            if (p == null) return false;
            p.SaveJson = null;
            Persist();
            return true;
        }, false);

        // ---------- рекорды и концовки ----------
        public static void AddRecord(int score, string ending) => Guard(() =>
        {
            if (PlayerId == 0) return false;
            data.Records.Add(new RecordData { Login = Login, Score = score, Ending = ending });
            Persist();
            return true;
        }, false);

        public static List<RecordRow> TopRecords(int count) =>
            data.Records.OrderByDescending(r => r.Score).Take(count)
                .Select(r => new RecordRow { Login = r.Login, Score = r.Score, Ending = r.Ending }).ToList();

        public static List<string> MyEndings() =>
            data.Records.Where(r => r.Login == Login).Select(r => r.Ending).Distinct().ToList();
    }
}
