using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using MySqlConnector;

namespace GameServer
{
    public sealed class DatabaseService
    {
        private const string DbConnectionString = "Server=127.0.0.1;Port=3306;Database=quizgame_db;Uid=root;Pwd=;CharSet=utf8mb4;";

        public bool TestConnection(out string error)
        {
            error = string.Empty;
            try
            {
                using var conn = new MySqlConnection(DbConnectionString);
                conn.Open();
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        public bool RegisterTeacher(string username, string password, int avatarIndex, out string error)
        {
            error = string.Empty;
            if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
            {
                error = "INVALID_INPUT";
                return false;
            }

            try
            {
                using var conn = new MySqlConnection(DbConnectionString);
                conn.Open();

                using (var checkCmd = new MySqlCommand("SELECT COUNT(*) FROM teachers WHERE username = @username;", conn))
                {
                    checkCmd.Parameters.AddWithValue("@username", username.Trim());
                    long count = Convert.ToInt64(checkCmd.ExecuteScalar());
                    if (count > 0)
                    {
                        error = "USERNAME_EXISTS";
                        return false;
                    }
                }

                string hash = HashPassword(password);
                using var insertCmd = new MySqlCommand(
                    "INSERT INTO teachers (username, password_hash, avatar_index) VALUES (@username, @password_hash, @avatar_index);",
                    conn);
                insertCmd.Parameters.AddWithValue("@username", username.Trim());
                insertCmd.Parameters.AddWithValue("@password_hash", hash);
                insertCmd.Parameters.AddWithValue("@avatar_index", Math.Max(0, avatarIndex));
                insertCmd.ExecuteNonQuery();
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        public bool LoginTeacher(string username, string password, out int teacherId, out int avatarIndex, out string error)
        {
            teacherId = 0;
            avatarIndex = 0;
            error = string.Empty;

            if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
            {
                error = "INVALID_INPUT";
                return false;
            }

            try
            {
                using var conn = new MySqlConnection(DbConnectionString);
                conn.Open();

                using var cmd = new MySqlCommand(
                    "SELECT id, password_hash, avatar_index FROM teachers WHERE username = @username LIMIT 1;",
                    conn);
                cmd.Parameters.AddWithValue("@username", username.Trim());

                using var reader = cmd.ExecuteReader();
                if (!reader.Read())
                {
                    error = "INVALID_CREDENTIALS";
                    return false;
                }

                int id = reader.GetInt32("id");
                string storedHash = reader.GetString("password_hash");
                if (!string.Equals(storedHash, HashPassword(password), StringComparison.Ordinal))
                {
                    error = "INVALID_CREDENTIALS";
                    return false;
                }

                teacherId = id;
                avatarIndex = reader.IsDBNull(reader.GetOrdinal("avatar_index")) ? 0 : reader.GetInt32("avatar_index");
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        public bool UpdateTeacherAvatar(int teacherId, int avatarIndex, out string error)
        {
            error = string.Empty;
            if (teacherId <= 0)
            {
                error = "INVALID_TEACHER";
                return false;
            }

            try
            {
                using var conn = new MySqlConnection(DbConnectionString);
                conn.Open();

                using var cmd = new MySqlCommand(
                    "UPDATE teachers SET avatar_index = @avatar_index WHERE id = @id;",
                    conn);
                cmd.Parameters.AddWithValue("@avatar_index", Math.Max(0, avatarIndex));
                cmd.Parameters.AddWithValue("@id", teacherId);
                cmd.ExecuteNonQuery();
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        public bool SaveQuestion(
            int teacherId,
            string setTitle,
            string content,
            string optionA,
            string optionB,
            string optionC,
            string optionD,
            int correctOption,
            out string error)
        {
            error = string.Empty;
            if (teacherId <= 0 ||
                string.IsNullOrWhiteSpace(setTitle) ||
                string.IsNullOrWhiteSpace(content) ||
                string.IsNullOrWhiteSpace(optionA) ||
                string.IsNullOrWhiteSpace(optionB) ||
                string.IsNullOrWhiteSpace(optionC) ||
                string.IsNullOrWhiteSpace(optionD) ||
                correctOption < 1 || correctOption > 4)
            {
                error = "INVALID_QUESTION_DATA";
                return false;
            }

            try
            {
                using var conn = new MySqlConnection(DbConnectionString);
                conn.Open();

                int setId = GetOrCreateQuestionSetId(conn, teacherId, setTitle.Trim());

                using var insertCmd = new MySqlCommand(
                    @"INSERT INTO questions (question_set_id, content, option_a, option_b, option_c, option_d, correct_option)
                      VALUES (@setId, @content, @a, @b, @c, @d, @correct);",
                    conn);
                insertCmd.Parameters.AddWithValue("@setId", setId);
                insertCmd.Parameters.AddWithValue("@content", content.Trim());
                insertCmd.Parameters.AddWithValue("@a", optionA.Trim());
                insertCmd.Parameters.AddWithValue("@b", optionB.Trim());
                insertCmd.Parameters.AddWithValue("@c", optionC.Trim());
                insertCmd.Parameters.AddWithValue("@d", optionD.Trim());
                insertCmd.Parameters.AddWithValue("@correct", correctOption);
                insertCmd.ExecuteNonQuery();
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        public List<string> GetQuestionsBySetTitle(string setTitle)
        {
            List<string> results = new List<string>();
            if (string.IsNullOrWhiteSpace(setTitle)) return results;

            try
            {
                using var conn = new MySqlConnection(DbConnectionString);
                conn.Open();

                using var cmd = new MySqlCommand(
                    @"SELECT q.content, q.option_a, q.option_b, q.option_c, q.option_d, q.correct_option
                      FROM questions q
                      INNER JOIN question_sets qs ON q.question_set_id = qs.id
                      WHERE qs.title = @title
                      ORDER BY q.id ASC;",
                    conn);
                cmd.Parameters.AddWithValue("@title", setTitle.Trim());

                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                {
                    string line = $"{reader.GetString("content")}|{reader.GetString("option_a")}|{reader.GetString("option_b")}|{reader.GetString("option_c")}|{reader.GetString("option_d")}|{reader.GetInt32("correct_option")}";
                    results.Add(line);
                }
            }
            catch
            {
                // Trả về danh sách rỗng để server fallback về file txt nếu MySQL chưa bật
            }

            return results;
        }

        private static int GetOrCreateQuestionSetId(MySqlConnection conn, int teacherId, string title)
        {
            using (var findCmd = new MySqlCommand(
                "SELECT id FROM question_sets WHERE teacher_id = @teacherId AND title = @title LIMIT 1;",
                conn))
            {
                findCmd.Parameters.AddWithValue("@teacherId", teacherId);
                findCmd.Parameters.AddWithValue("@title", title);
                object? existing = findCmd.ExecuteScalar();
                if (existing != null && existing != DBNull.Value)
                {
                    return Convert.ToInt32(existing);
                }
            }

            using var insertCmd = new MySqlCommand(
                "INSERT INTO question_sets (teacher_id, title) VALUES (@teacherId, @title); SELECT LAST_INSERT_ID();",
                conn);
            insertCmd.Parameters.AddWithValue("@teacherId", teacherId);
            insertCmd.Parameters.AddWithValue("@title", title);
            return Convert.ToInt32(insertCmd.ExecuteScalar());
        }

        private static string HashPassword(string password)
        {
            byte[] bytes = SHA256.HashData(Encoding.UTF8.GetBytes(password));
            StringBuilder sb = new StringBuilder(bytes.Length * 2);
            foreach (byte b in bytes)
            {
                sb.Append(b.ToString("x2"));
            }
            return sb.ToString();
        }
    }
}
