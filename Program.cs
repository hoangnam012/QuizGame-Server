using System;
using System.Drawing;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Diagnostics;

namespace GameServer
{
    public static class Program
    {
        [STAThread]
        public static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new ServerDashboard());
        }
    }

    public class ServerDashboard : Form
    {
        private Color bgMain = Color.FromArgb(20, 20, 30);
        private Color bgPanel = Color.FromArgb(35, 35, 50);
        private Color btnPurple = Color.FromArgb(128, 90, 255);
        private Color textLight = Color.WhiteSmoke;
        private Color textDim = Color.LightGray;
        private Color textGreen = Color.FromArgb(0, 255, 127);

        private Button btnStartStop;
        private Label lblStatus, lblPeersCount, lblUptime, lblMsgCount;
        private DataGridView dgvClients;
        private RichTextBox txtLogs;
        private System.Windows.Forms.Timer uptimeTimer;
        private Stopwatch stopwatch;

        private TcpListener _server;
        private CancellationTokenSource _cancellationTokenSource;
        private bool _isRunning = false;
        private int _activePeers = 0;

        private Dictionary<string, Room> _roomManager = new Dictionary<string, Room>();
        private Dictionary<string, NetworkStream> _clientStreams = new Dictionary<string, NetworkStream>();
        private int _msgHandled = 0;
        private readonly InviteCoordinator _inviteCoordinator = new InviteCoordinator();
        private readonly DatabaseService _dbService = new DatabaseService();
        private readonly Random _random = new Random();

        public ServerDashboard()
        {
            SetupModernUI();

            uptimeTimer = new System.Windows.Forms.Timer { Interval = 1000 };
            uptimeTimer.Tick += (s, e) =>
            {
                if (stopwatch != null && stopwatch.IsRunning)
                {
                    TimeSpan ts = stopwatch.Elapsed;
                    lblUptime.Text = string.Format("{0:00}:{1:00}:{2:00}", ts.Hours, ts.Minutes, ts.Seconds);
                }
            };
        }

        private void SetupModernUI()
        {
            this.Text = "Game Server ";
            this.Size = new Size(1050, 750);
            this.StartPosition = FormStartPosition.CenterScreen;
            this.BackColor = bgMain;
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;

            // --- HEADER ---
            Label lblTitle = new Label { Text = "Server", Font = new Font("Segoe UI", 16, FontStyle.Bold), ForeColor = textLight, Location = new Point(70, 20), AutoSize = true };
            Label lblSub = new Label { Text = "Game Thi Đấu Trẻ Em - Central Registry", Font = new Font("Segoe UI", 9), ForeColor = textDim, Location = new Point(73, 50), AutoSize = true };

            lblStatus = new Label { Text = "● STOPPED", Font = new Font("Segoe UI", 10, FontStyle.Bold), ForeColor = Color.Tomato, Location = new Point(650, 30), AutoSize = true };
            Label lblPort = new Label { Text = "Port: 8888", Font = new Font("Segoe UI", 10), ForeColor = textDim, Location = new Point(760, 30), AutoSize = true };

            btnStartStop = new Button { Text = "Khởi động", Font = new Font("Segoe UI", 10, FontStyle.Bold), Location = new Point(850, 20), Size = new Size(150, 40), BackColor = btnPurple, ForeColor = textLight, FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand };
            btnStartStop.FlatAppearance.BorderSize = 0;
            btnStartStop.Click += BtnStartStop_Click;

            this.Controls.Add(lblTitle); this.Controls.Add(lblSub); this.Controls.Add(lblStatus); this.Controls.Add(lblPort); this.Controls.Add(btnStartStop);

            // --- 3 STAT PANELS ---
            Panel pnlPeers = CreateCard(20, 90, 310, 100, "Clients Online");
            lblPeersCount = new Label { Text = "0", Font = new Font("Segoe UI", 24, FontStyle.Bold), ForeColor = btnPurple, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter };
            pnlPeers.Controls.Add(lblPeersCount);

            Panel pnlUptime = CreateCard(350, 90, 330, 100, "Uptime Server");
            lblUptime = new Label { Text = "00:00:00", Font = new Font("Segoe UI", 24, FontStyle.Bold), ForeColor = Color.DodgerBlue, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter };
            pnlUptime.Controls.Add(lblUptime);

            Panel pnlMsg = CreateCard(700, 90, 310, 100, "Tin nhắn xử lý");
            lblMsgCount = new Label { Text = "0", Font = new Font("Segoe UI", 24, FontStyle.Bold), ForeColor = Color.LightSeaGreen, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter };
            pnlMsg.Controls.Add(lblMsgCount);

            this.Controls.Add(pnlPeers); this.Controls.Add(pnlUptime); this.Controls.Add(pnlMsg);

            // --- DATAGRIDVIEW ---
            Label lblGridTitle = new Label { Text = "Clients đang Online", Font = new Font("Segoe UI", 12, FontStyle.Bold), ForeColor = textLight, Location = new Point(20, 215), AutoSize = true };
            this.Controls.Add(lblGridTitle);

            dgvClients = new DataGridView
            {
                Location = new Point(20, 250),
                Size = new Size(990, 200),
                BackgroundColor = bgPanel,
                ForeColor = textLight,
                GridColor = Color.FromArgb(50, 50, 70),
                BorderStyle = BorderStyle.None,
                EnableHeadersVisualStyles = false,
                AllowUserToAddRows = false,
                ReadOnly = true,
                RowHeadersVisible = false,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect
            };

            dgvClients.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(25, 25, 35);
            dgvClients.ColumnHeadersDefaultCellStyle.ForeColor = textDim;
            dgvClients.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI", 10, FontStyle.Regular);
            dgvClients.DefaultCellStyle.BackColor = bgPanel;
            dgvClients.DefaultCellStyle.SelectionBackColor = btnPurple;
            dgvClients.DefaultCellStyle.Font = new Font("Segoe UI", 10, FontStyle.Regular);

            dgvClients.Columns.Add("ID", "#");
            dgvClients.Columns[0].Width = 40;
            dgvClients.Columns.Add("Username", "Username");
            dgvClients.Columns.Add("IP", "Địa chỉ IP");
            dgvClients.Columns.Add("TimeIn", "Thời gian vào"); // Đã khôi phục
            dgvClients.Columns.Add("TimeOut", "Thời gian ra");  // Đã khôi phục
            dgvClients.Columns.Add("Status", "Trạng thái");
            dgvClients.Columns.Add("Action", "Hành động");
            this.Controls.Add(dgvClients);

            // --- LOG CONSOLE ---
            Label lblLogTitle = new Label { Text = "Server Log Console", Font = new Font("Segoe UI", 12, FontStyle.Bold), ForeColor = textLight, Location = new Point(20, 475), AutoSize = true };
            this.Controls.Add(lblLogTitle);

            txtLogs = new RichTextBox
            {
                Location = new Point(20, 510),
                Size = new Size(990, 180),
                BackColor = Color.FromArgb(10, 10, 15),
                ForeColor = textGreen,
                Font = new Font("Consolas", 10),
                BorderStyle = BorderStyle.None,
                ReadOnly = true
            };
            this.Controls.Add(txtLogs);
        }

        private Panel CreateCard(int x, int y, int w, int h, string title)
        {
            Panel p = new Panel { Location = new Point(x, y), Size = new Size(w, h), BackColor = bgPanel };
            Label l = new Label { Text = title, ForeColor = textDim, Font = new Font("Segoe UI", 9), Location = new Point(10, 10), AutoSize = true };
            p.Controls.Add(l);
            return p;
        }

        private async void BtnStartStop_Click(object? sender, EventArgs e)
        {
            if (!_isRunning)
            {
                _isRunning = true;
                btnStartStop.Text = "Dừng Server";
                lblStatus.Text = "● RUNNING";
                lblStatus.ForeColor = textGreen;

                stopwatch = Stopwatch.StartNew();
                uptimeTimer.Start();
                Log("[INFO] ====== Tracker Server khởi động thành công ======");
                Log("[INFO] Lắng nghe tại cổng: 8888");
                if (_dbService.TestConnection(out string dbError))
                {
                    Log("[DB] Kết nối MySQL (quizgame_db) thành công.");
                }
                else
                {
                    Log($"[DB WARN] Chưa kết nối được MySQL (quizgame_db): {dbError}");
                }

                _cancellationTokenSource = new CancellationTokenSource();
                _server = new TcpListener(IPAddress.Any, 8888);
                _server.Start();

                try
                {
                    while (_isRunning)
                    {
                        TcpClient client = await _server.AcceptTcpClientAsync(_cancellationTokenSource.Token);
                        HandleClient(client);
                    }
                }
                catch (OperationCanceledException) { }
            }
            else
            {
                _isRunning = false;
                btnStartStop.Text = "Khởi động";
                lblStatus.Text = "● STOPPED";
                lblStatus.ForeColor = Color.Tomato;

                uptimeTimer.Stop();
                stopwatch.Stop();
                _cancellationTokenSource?.Cancel();
                _server?.Stop();
                Log("[WARN] ====== Server đã dừng hoạt động ======");
            }
        }

        private void HandleClient(TcpClient client)
        {
            string ip = ((IPEndPoint)client.Client.RemoteEndPoint!).ToString();
            string timeIn = DateTime.Now.ToString("HH:mm:ss");
            string defaultUser = "Unknown_Kid";

            Log($"[CONN] Client mới kết nối từ {ip}");

            this.Invoke((MethodInvoker)delegate
            {
                dgvClients.Rows.Add(dgvClients.Rows.Count + 1, defaultUser, ip, timeIn, "-", "Online", "Đang trong phòng");
                _activePeers++;
                lblPeersCount.Text = _activePeers.ToString();
            });

            Task.Run(async () =>
            {
                try
                {
                    NetworkStream stream = client.GetStream();
                    _clientStreams[ip] = stream;
                    byte[] buffer = new byte[4096];

                    while (client.Connected)
                    {
                        if (client.Client.Poll(0, SelectMode.SelectRead) && client.Client.Available == 0)
                        {
                            break;
                        }
                        if (stream.DataAvailable)
                        {
                            int bytes = await stream.ReadAsync(buffer, 0, buffer.Length);
                            if (bytes > 0)
                            {
                                string raw = System.Text.Encoding.UTF8.GetString(buffer, 0, bytes);
                                string[] packets = raw.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
                                foreach (string packet in packets)
                                {
                                    ProcessMessage(ip, packet, stream);
                                }
                            }
                        }
                        await Task.Delay(100);
                    }
                }
                catch { }
                finally
                {
                    string timeOut = DateTime.Now.ToString("HH:mm:ss");
                    this.Invoke((MethodInvoker)delegate
                    {
                        string discUser = GetUsernameByIP(ip);
                        UpdateClientDisconnect(ip, timeOut);
                        _activePeers = Math.Max(0, _activePeers - 1);
                        lblPeersCount.Text = _activePeers.ToString();
                        Log($"[DISC] Client {ip} đã ngắt kết nối.");

                        string roomToRemove = "";
                        foreach (var r in _roomManager)
                        {
                            if (r.Value.HostIP == ip)
                            {
                                roomToRemove = r.Key;
                                break;
                            }
                        }

                        if (roomToRemove != "")
                        {
                            _roomManager.Remove(roomToRemove);
                            Log($"[ROOM] Đã giải tán phòng {roomToRemove} vì Host đã thoát game!");
                        }

                        foreach (var kvp in _roomManager.ToList())
                        {
                            int removed = kvp.Value.Players.RemoveAll(p => p.Equals(discUser, StringComparison.OrdinalIgnoreCase));
                            if (removed > 0)
                            {
                                kvp.Value.PlayerScores.Remove(discUser);
                                if (kvp.Value.Players.Count == 0)
                                {
                                    _roomManager.Remove(kvp.Key);
                                }
                                else
                                {
                                    string updatedList = string.Join(",", kvp.Value.Players);
                                    BroadcastToRoom(kvp.Key, $"LOBBY_UPDATE:{updatedList}");
                                }
                            }
                        }
                    });
                }
            });
        }

        private void ProcessMessage(string ip, string msg, NetworkStream stream)
        {
            msg = msg.Trim().Replace("\0", "");
            Log($"[DEBUG] Vừa nhận được từ {ip}: {msg}");
            this.Invoke((MethodInvoker)delegate
            {
                _msgHandled++;
                lblMsgCount.Text = _msgHandled.ToString();

                foreach (DataGridViewRow row in dgvClients.Rows)
                {
                    if (row.Cells[2].Value.ToString() == ip && row.Cells[5].Value.ToString() == "Online")
                    {
                        if (msg.StartsWith("LOGIN:"))
                        {
                            string user = msg.Substring(6).Trim();
                            if (string.IsNullOrWhiteSpace(user))
                            {
                                SendToClient(stream, "LOGIN_FAIL:INVALID_USERNAME");
                            }
                            else if (GetStreamByUsername(user) != null)
                            {
                                SendToClient(stream, "LOGIN_FAIL:ALREADY_LOGGED_IN");
                                Log($"[LOGIN] Từ chối {user} ({ip}) vì tài khoản đang online ở nơi khác.");
                            }
                            else
                            {
                                row.Cells[1].Value = user;
                                Log($"[LOGIN] {user} ({ip}) online.");

                                SendToClient(stream, "LOGIN_SUCCESS");
                                Log($"[SERVER -> {user}] Đã phản hồi: LOGIN_SUCCESS");
                            }
                        }

                        // Tạo phòng

                        else if (msg.StartsWith("CREATE_ROOM:"))
                        {
                            string[] parts = msg.Split(':');

                            // Hỗ trợ CREATE_ROOM:MãPhòng:ChuyênĐề hoặc CREATE_ROOM:MãPhòng:ChuyênĐề:ThờiGianGiây
                            if (parts.Length == 3 || parts.Length == 4)
                            {
                                string roomCode = parts[1].Trim();
                                string subject = parts[2].Trim(); // Đây là tên chuyên đề (PhanSo, HonSo,...)
                                int questionTimeSeconds = 10;
                                if (parts.Length == 4 && int.TryParse(parts[3].Trim(), out int parsedTime))
                                {
                                    questionTimeSeconds = Math.Clamp(parsedTime, 5, 120);
                                }

                                if (_roomManager.ContainsKey(roomCode))
                                {
                                    SendToClient(stream, "ROOM_EXISTS");
                                    Log($"[CẢNH BÁO] {ip} cố tạo phòng {roomCode} nhưng mã này đã tồn tại!");
                                }
                                else
                                {
                                    string hostName = GetUsernameByIP(ip);

                                    Room newRoom = new Room
                                    {
                                        RoomCode = roomCode,
                                        ClassName = "ToanHoc", // Gán mặc định hoặc bỏ qua biến này nếu không xài
                                        Subject = subject,
                                        HostIP = ip,
                                        QuestionTimeSeconds = questionTimeSeconds
                                    };

                                    newRoom.Players.Add(hostName);
                                    _roomManager.Add(roomCode, newRoom);

                                    SendToClient(stream, "CREATE_SUCCESS");
                                    row.Cells[6].Value = $"Đang Host phòng: {roomCode}";
                                    Log($"[ROOM] Tạo phòng thành công! Mã: {roomCode} | Chuyên đề: {subject} | Thời gian: {questionTimeSeconds}s | Host: {hostName}");

                                    string initialPlayerList = string.Join(",", _roomManager[roomCode].Players);
                                    SendToClient(stream, $"LOBBY_UPDATE:{initialPlayerList}");
                                }
                            }
                        }
                        else if (msg.StartsWith("JOIN_ROOM:"))
                        {
                            string[] parts = msg.Split(':');
                            if (parts.Length == 2)
                            {
                                string roomCode = parts[1].Trim();

                                if (_roomManager.ContainsKey(roomCode))
                                {
                                    string joinerName = GetUsernameByIP(ip);
                                    _roomManager[roomCode].Players.Add(joinerName);

                                    SendToClient(stream, "JOIN_SUCCESS");

                                    row.Cells[6].Value = $"Đang chơi phòng: {roomCode}";
                                    Log($"[ROOM] {row.Cells[1].Value} (IP: {ip}) đã chui vào phòng {roomCode} thành công!");

                                    string playerList = string.Join(",", _roomManager[roomCode].Players);

                                    BroadcastToRoom(roomCode, $"LOBBY_UPDATE:{playerList}");
                                }
                                else
                                {
                                    SendToClient(stream, "ROOM_NOT_FOUND");
                                    Log($"[CẢNH BÁO] {ip} tìm phòng {roomCode} nhưng phòng không tồn tại!");
                                }
                            }
                        }
                        else if (msg.StartsWith("GET_LOBBY:"))
                        {
                            string reqCode = msg.Split(':')[1].Trim();
                            if (_roomManager.ContainsKey(reqCode))
                            {
                                string playerList = string.Join(",", _roomManager[reqCode].Players);

                                SendToClient(stream, $"LOBBY_UPDATE:{playerList}");
                                Log($"[LOBBY] Đã gửi danh sách người chơi phòng {reqCode} cho {ip}");
                            }
                        }
                        else if (msg.StartsWith("LEAVE_ROOM:"))
                        {
                            string[] parts = msg.Split(':');
                            string reqCode = parts.Length >= 2 ? parts[1].Trim() : string.Empty;
                            string leaverName = GetUsernameByIP(ip);

                            RemovePlayerFromRoom(reqCode, leaverName, ip);
                            row.Cells[6].Value = "Đang ở sảnh";
                            Log($"[ROOM] {leaverName} ({ip}) đã rời phòng {reqCode}.");
                        }
                        else if (msg.StartsWith("START_GAME:"))
                        {
                            try
                            {
                                string reqCode = msg.Split(':')[1].Trim();
                                if (_roomManager[reqCode].HostIP == ip)
                                {
                                    BroadcastToRoom(reqCode, $"GAME_STARTED:{reqCode}");

                                    _ = Task.Run(() => StartGameLoop(reqCode));

                                    Log($"[GAME] Host ({ip}) ĐÃ BẮT ĐẦU VÀO TRẬN phòng {reqCode}!");
                                }
                                else
                                {
                                    Log($"[CẢNH BÁO] {ip} bấm Play phòng {reqCode} nhưng KHÔNG PHẢI LÀ HOST!");
                                }
                            }
                            catch (Exception ex)
                            {
                                Log($"[LỖI START_GAME] {ex.Message}");
                            }
                        }
                        else if (msg.StartsWith("ACTION:"))
                        {
                            row.Cells[6].Value = msg.Substring(7).Trim();
                        }
                        else if (msg.StartsWith("ANSWER:"))
                        {
                            string[] parts = msg.Split(':');
                            if (parts.Length == 4)
                            {
                                string ansRoomCode = parts[1];
                                string ansUser = parts[2];
                                string ansIndex = parts[3];

                                if (_roomManager.ContainsKey(ansRoomCode))
                                {
                                    Room r = _roomManager[ansRoomCode];

                                    if (r.IsAcceptingAnswers)
                                    {
                                        if (!r.PlayerScores.ContainsKey(ansUser))
                                        {
                                            r.PlayerScores[ansUser] = 0;
                                        }

                                        if (ansIndex.Trim() == r.CurrentAnswer.Trim())
                                        {
                                            double timeTaken = (DateTime.Now - r.QuestionStartTime).TotalSeconds;
                                            int pointsToAdd = 1000 - (int)(timeTaken * 100);
                                            if (pointsToAdd < 100) pointsToAdd = 100;

                                            r.PlayerScores[ansUser] += pointsToAdd;
                                            Log($"[GAME] {ansUser} ĐÚNG! +{pointsToAdd} điểm. Tổng: {r.PlayerScores[ansUser]}");
                                            SendToClient(stream, $"ANSWER_RESULT:{r.CurrentAnswer}");
                                        }
                                        else
                                        {
                                            Log($"[GAME] {ansUser} SAI!");

                                            SendToClient(stream, $"ANSWER_RESULT:{r.CurrentAnswer}");
                                        }
                                    }
                                }
                            }
                        }
                        else if (msg == "GET_ONLINE_USERS")
                        {
                            // Trả về dạng: ONLINE_LIST:User1|0,User2|1 (1 = đang trong phòng, 0 = rảnh)
                            List<string> onlineUserEntries = new List<string>();
                            foreach (DataGridViewRow r in dgvClients.Rows)
                            {
                                if (r.Cells[5].Value?.ToString() == "Online" && r.Cells[1].Value != null)
                                {
                                    string uname = r.Cells[1].Value.ToString() ?? "";
                                    if (string.IsNullOrWhiteSpace(uname)) continue;
                                    int inRoomFlag = IsUserInAnyRoom(uname) ? 1 : 0;
                                    onlineUserEntries.Add($"{uname}|{inRoomFlag}");
                                }
                            }

                            string listUsers = string.Join(",", onlineUserEntries);
                            SendToClient(stream, $"ONLINE_LIST:{listUsers}");
                            Log($"[LOBBY] Đã gửi danh sách người chơi online cho {ip}");
                        }
                        else if (msg.StartsWith("INVITE:"))
                        {
                            string[] parts = msg.Split(':');
                            if (parts.Length == 3)
                            {
                                string sender = GetUsernameByIP(ip);
                                string receiver = parts[2].Trim();

                                if (sender.Equals("Unknown_Kid", StringComparison.OrdinalIgnoreCase))
                                {
                                    SendToClient(stream, "INVITE_ERROR:NOT_LOGGED_IN");
                                }
                                else if (GetStreamByUsername(receiver) == null)
                                {
                                    SendToClient(stream, "INVITE_ERROR:USER_OFFLINE");
                                }
                                else if (IsUserInAnyRoom(receiver))
                                {
                                    SendToClient(stream, "INVITE_ERROR:USER_IN_ROOM");
                                }
                                else if (!_inviteCoordinator.TryCreate(sender, receiver, out string error))
                                {
                                    SendToClient(stream, $"INVITE_ERROR:{error}");
                                }
                                else
                                {
                                    SendToUser(receiver, $"INVITE_RECEIVED:{sender}");
                                    SendToClient(stream, $"INVITE_SENT:{receiver}");
                                    Log($"[INVITE] {sender} đã gửi lời mời thách đấu tới {receiver}");
                                }
                            }
                        }
                        else if (msg.StartsWith("INVITE_ACCEPT:"))
                        {
                            string[] parts = msg.Split(':');
                            if (parts.Length == 3)
                            {
                                string sender = parts[1].Trim();
                                string receiver = GetUsernameByIP(ip);

                                if (!_inviteCoordinator.TryAccept(receiver, sender, out PendingInvite invite, out string error))
                                {
                                    SendToClient(stream, $"INVITE_ERROR:{error}");
                                }
                                else if (!TryCreateInviteRoom(invite, out string roomCode))
                                {
                                    SendToClient(stream, "INVITE_ERROR:ROOM_CREATE_FAILED");
                                }
                                else
                                {
                                    string acceptedPacket = $"INVITE_ACCEPTED:{invite.Sender}:{invite.Receiver}:{roomCode}";
                                    SendToUser(invite.Sender, acceptedPacket);
                                    SendToUser(invite.Receiver, acceptedPacket);
                                    if (_roomManager.TryGetValue(roomCode, out Room? acceptedRoom))
                                    {
                                        BroadcastToRoom(roomCode, $"LOBBY_UPDATE:{string.Join(",", acceptedRoom.Players)}");
                                    }
                                    Log($"[INVITE] {invite.Receiver} đã chấp nhận lời mời của {invite.Sender}. Phòng {roomCode}");
                                }
                            }
                        }
                        else if (msg.StartsWith("INVITE_REJECT:"))
                        {
                            string[] parts = msg.Split(':');
                            if (parts.Length == 3)
                            {
                                string sender = parts[1].Trim();
                                string receiver = GetUsernameByIP(ip);

                                if (_inviteCoordinator.TryReject(receiver, sender, out string error))
                                {
                                    SendToUser(sender, $"INVITE_REJECTED:{receiver}");
                                    SendToClient(stream, $"INVITE_REJECTED:{receiver}");
                                }
                                else
                                {
                                    SendToClient(stream, $"INVITE_ERROR:{error}");
                                }
                            }
                        }
                        else if (msg.StartsWith("TEACHER_SIGNUP:"))
                        {
                            string[] parts = msg.Split(':', 4);
                            if (parts.Length >= 3)
                            {
                                string username = parts[1].Trim();
                                string password = parts[2];
                                int avatarIndex = 0;
                                if (parts.Length == 4)
                                {
                                    int.TryParse(parts[3].Trim(), out avatarIndex);
                                }

                                if (_dbService.RegisterTeacher(username, password, avatarIndex, out string error))
                                {
                                    SendToClient(stream, "TEACHER_SIGNUP_SUCCESS");
                                    Log($"[TEACHER] Đăng ký tài khoản giáo viên thành công: {username} (Avatar={avatarIndex})");
                                }
                                else
                                {
                                    SendToClient(stream, $"TEACHER_SIGNUP_FAIL:{error}");
                                    Log($"[TEACHER] Đăng ký thất bại ({username}): {error}");
                                }
                            }
                            else
                            {
                                SendToClient(stream, "TEACHER_SIGNUP_FAIL:INVALID_FORMAT");
                            }
                        }
                        else if (msg.StartsWith("TEACHER_LOGIN:"))
                        {
                            string[] parts = msg.Split(':', 3);
                            if (parts.Length == 3)
                            {
                                string username = parts[1].Trim();
                                string password = parts[2];

                                if (_dbService.LoginTeacher(username, password, out int teacherId, out int avatarIndex, out string error))
                                {
                                    if (GetStreamByUsername(username) != null)
                                    {
                                        SendToClient(stream, "TEACHER_LOGIN_FAIL:ALREADY_LOGGED_IN");
                                        Log($"[TEACHER] Từ chối đăng nhập {username} ({ip}) vì tài khoản đang online ở nơi khác.");
                                    }
                                    else
                                    {
                                        row.Cells[1].Value = username;
                                        row.Cells[6].Value = "Giáo viên";
                                        SendToClient(stream, $"TEACHER_LOGIN_SUCCESS:{teacherId}:{username}:{avatarIndex}");
                                        Log($"[TEACHER] Giáo viên {username} (ID={teacherId}, Avatar={avatarIndex}) đã đăng nhập.");
                                    }
                                }
                                else
                                {
                                    SendToClient(stream, $"TEACHER_LOGIN_FAIL:{error}");
                                    Log($"[TEACHER] Đăng nhập thất bại ({username}): {error}");
                                }
                            }
                            else
                            {
                                SendToClient(stream, "TEACHER_LOGIN_FAIL:INVALID_FORMAT");
                            }
                        }
                        else if (msg.StartsWith("TEACHER_SET_AVATAR:"))
                        {
                            string[] parts = msg.Split(':', 3);
                            if (parts.Length == 3 &&
                                int.TryParse(parts[1].Trim(), out int teacherId) &&
                                int.TryParse(parts[2].Trim(), out int avatarIndex))
                            {
                                if (_dbService.UpdateTeacherAvatar(teacherId, avatarIndex, out string error))
                                {
                                    SendToClient(stream, $"TEACHER_AVATAR_UPDATED:{avatarIndex}");
                                    Log($"[TEACHER] Đã cập nhật avatar={avatarIndex} cho TeacherID={teacherId}");
                                }
                                else
                                {
                                    SendToClient(stream, $"TEACHER_AVATAR_FAIL:{error}");
                                }
                            }
                        }
                        else if (msg.StartsWith("TEACHER_CREATE_QUESTION:"))
                        {
                            string payload = msg.Substring("TEACHER_CREATE_QUESTION:".Length);
                            string[] parts = payload.Split('|');
                            if (parts.Length == 8 &&
                                int.TryParse(parts[0].Trim(), out int teacherId) &&
                                int.TryParse(parts[7].Trim(), out int correctOption))
                            {
                                string setTitle = parts[1].Trim();
                                string content = parts[2].Trim();
                                string optA = parts[3].Trim();
                                string optB = parts[4].Trim();
                                string optC = parts[5].Trim();
                                string optD = parts[6].Trim();

                                if (_dbService.SaveQuestion(teacherId, setTitle, content, optA, optB, optC, optD, correctOption, out string error))
                                {
                                    SendToClient(stream, $"CREATE_QUESTION_SUCCESS:{setTitle}");
                                    Log($"[TEACHER] Đã lưu câu hỏi mới vào bộ '{setTitle}' (TeacherID={teacherId}).");
                                }
                                else
                                {
                                    SendToClient(stream, $"CREATE_QUESTION_FAIL:{error}");
                                    Log($"[TEACHER] Lưu câu hỏi thất bại: {error}");
                                }
                            }
                            else
                            {
                                SendToClient(stream, "CREATE_QUESTION_FAIL:INVALID_FORMAT");
                            }
                        }
                        break;
                    }
                }
            });
        }
        private void RemovePlayerFromRoom(string roomCode, string username, string clientIp)
        {
            List<string> targetCodes = new List<string>();
            if (!string.IsNullOrWhiteSpace(roomCode) && _roomManager.ContainsKey(roomCode))
            {
                targetCodes.Add(roomCode);
            }
            else
            {
                foreach (var kvp in _roomManager)
                {
                    if (kvp.Value.Players.Any(p => p.Equals(username, StringComparison.OrdinalIgnoreCase)) ||
                        kvp.Value.HostIP == clientIp)
                    {
                        targetCodes.Add(kvp.Key);
                    }
                }
            }

            foreach (string code in targetCodes)
            {
                if (!_roomManager.TryGetValue(code, out Room? room)) continue;

                room.Players.RemoveAll(p => p.Equals(username, StringComparison.OrdinalIgnoreCase));
                room.PlayerScores.Remove(username);

                if (room.Players.Count == 0)
                {
                    _roomManager.Remove(code);
                    Log($"[ROOM] Đã đóng phòng {code} vì không còn người chơi.");
                }
                else
                {
                    if (room.HostIP == clientIp)
                    {
                        string? nextHostIp = GetIpByUsername(room.Players[0]);
                        if (!string.IsNullOrEmpty(nextHostIp))
                        {
                            room.HostIP = nextHostIp;
                        }
                    }

                    string updatedList = string.Join(",", room.Players);
                    BroadcastToRoom(code, $"LOBBY_UPDATE:{updatedList}");
                }
            }
        }

        private bool IsUserInAnyRoom(string username)
        {
            foreach (var room in _roomManager.Values)
            {
                foreach (string p in room.Players)
                {
                    if (p.Equals(username, StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        private NetworkStream? GetStreamByUsername(string username)
        {
            foreach (DataGridViewRow row in dgvClients.Rows)
            {
                if (row.Cells[1].Value?.ToString()?.Equals(username, StringComparison.OrdinalIgnoreCase) == true &&
                    row.Cells[5].Value?.ToString() == "Online" &&
                    row.Cells[2].Value != null)
                {
                    string ip = row.Cells[2].Value.ToString();
                    if (_clientStreams.TryGetValue(ip, out NetworkStream? clientStream))
                    {
                        return clientStream;
                    }
                }
            }

            return null;
        }

        private void SendToUser(string username, string message)
        {
            NetworkStream? clientStream = GetStreamByUsername(username);
            if (clientStream != null)
            {
                SendToClient(clientStream, message);
            }
        }

        private bool TryCreateInviteRoom(PendingInvite invite, out string roomCode)
        {
            roomCode = string.Empty;
            string? hostIp = GetIpByUsername(invite.Sender);
            if (hostIp == null || GetStreamByUsername(invite.Receiver) == null)
            {
                return false;
            }

            Room? existingHostRoom = null;
            string? existingHostRoomCode = null;
            foreach (var kvp in _roomManager)
            {
                if (kvp.Value.HostIP == hostIp)
                {
                    existingHostRoomCode = kvp.Key;
                    existingHostRoom = kvp.Value;
                    break;
                }
            }

            if (existingHostRoom != null && !string.IsNullOrEmpty(existingHostRoomCode))
            {
                roomCode = existingHostRoomCode;
                if (!existingHostRoom.Players.Contains(invite.Receiver))
                {
                    existingHostRoom.Players.Add(invite.Receiver);
                }

                SetClientAction(invite.Sender, $"Đang Host phòng: {roomCode}");
                SetClientAction(invite.Receiver, $"Đang chơi phòng: {roomCode}");
                return true;
            }

            for (int attempt = 0; attempt < 20; attempt++)
            {
                string candidate = _random.Next(100000, 1000000).ToString();
                if (!_roomManager.ContainsKey(candidate))
                {
                    roomCode = candidate;
                    break;
                }
            }

            if (string.IsNullOrEmpty(roomCode))
            {
                return false;
            }

            Room room = new Room
            {
                RoomCode = roomCode,
                ClassName = "ToanHoc",
                Subject = "PhanSo",
                HostIP = hostIp,
                QuestionTimeSeconds = 10
            };
            room.Players.Add(invite.Sender);
            room.Players.Add(invite.Receiver);
            _roomManager.Add(roomCode, room);

            SetClientAction(invite.Sender, $"Đang chơi phòng: {roomCode}");
            SetClientAction(invite.Receiver, $"Đang chơi phòng: {roomCode}");
            return true;
        }

        private string? GetIpByUsername(string username)
        {
            foreach (DataGridViewRow row in dgvClients.Rows)
            {
                if (row.Cells[1].Value?.ToString()?.Equals(username, StringComparison.OrdinalIgnoreCase) == true &&
                    row.Cells[5].Value?.ToString() == "Online" &&
                    row.Cells[2].Value != null)
                {
                    return row.Cells[2].Value.ToString();
                }
            }

            return null;
        }

        private void SetClientAction(string username, string action)
        {
            foreach (DataGridViewRow row in dgvClients.Rows)
            {
                if (row.Cells[1].Value?.ToString()?.Equals(username, StringComparison.OrdinalIgnoreCase) == true &&
                    row.Cells[5].Value?.ToString() == "Online")
                {
                    row.Cells[6].Value = action;
                }
            }
        }
        private void BroadcastToRoom(string roomCode, string message)
        {
            if (!_roomManager.ContainsKey(roomCode)) return;
            List<string> playersInRoom = _roomManager[roomCode].Players;

            this.Invoke((MethodInvoker)delegate
            {
                foreach (DataGridViewRow r in dgvClients.Rows)
                {
                    string ip = r.Cells[2].Value.ToString();
                    string name = r.Cells[1].Value.ToString();

                    if (r.Cells[5].Value.ToString() == "Online" && playersInRoom.Contains(name))
                    {
                        if (_clientStreams.ContainsKey(ip))
                        {
                            SendToClient(_clientStreams[ip], message);
                        }
                    }
                }
            });
        }
        private async Task StartGameLoop(string roomCode)
        {
            try
            {
                Room room = _roomManager[roomCode];
                string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                string filePath = System.IO.Path.Combine(baseDir, "Data", room.ClassName, $"{room.Subject}.txt");

                List<string> questions = _dbService.GetQuestionsBySetTitle(room.Subject);
                if (questions.Count > 0)
                {
                    Log($"[GAME] Đã nạp {questions.Count} câu hỏi từ MySQL cho bộ '{room.Subject}' (phòng {roomCode})");
                }
                else if (System.IO.File.Exists(filePath))
                {
                    questions = new List<string>(System.IO.File.ReadAllLines(filePath));
                    Log($"[GAME] Đã nạp thành công {questions.Count} câu hỏi môn {room.Subject} cho phòng {roomCode}");
                }
                else
                {
                    Log($"[CẢNH BÁO] Không tìm thấy đề thi: {filePath}. Sẽ dùng câu hỏi dự phòng!");
                    questions.Add("Lỗi không tìm thấy đề thi, vui lòng báo Admin!|A. Ok|B. Dạ|C. Vâng|D. Biết rồi|1");
                }


                for (int i = 0; i < questions.Count; i++)
                {
                    if (!_roomManager.ContainsKey(roomCode) || room.Players.Count == 0)
                    {
                        break;
                    }

                    string[] qData = questions[i].Split('|');
                    room.CurrentAnswer = qData[5];
                    room.QuestionStartTime = DateTime.Now;
                    room.IsAcceptingAnswers = true;

                    int questionSeconds = room.QuestionTimeSeconds > 0 ? room.QuestionTimeSeconds : 10;
                    string packet = $"QUESTION:{qData[0]}|{qData[1]}|{qData[2]}|{qData[3]}|{qData[4]}|{qData[5]}|{questionSeconds}";
                    BroadcastToRoom(roomCode, packet);
                    Log($"[GAME] Phòng {roomCode} Đang chạy câu {i + 1} ({questionSeconds}s)");

                    await Task.Delay(questionSeconds * 1000);
                    room.IsAcceptingAnswers = false;

                    if (!_roomManager.ContainsKey(roomCode) || room.Players.Count == 0)
                    {
                        break;
                    }

                    if ((i + 1) % 5 == 0 || i == questions.Count - 1)
                    {
                        Log($"[GAME] Đang tính toán Bảng Xếp Hạng cho phòng {roomCode}...");

                        var sortedScores = room.Players
                            .Distinct(StringComparer.OrdinalIgnoreCase)
                            .Select(p => new
                            {
                                Name = p,
                                Score = room.PlayerScores.TryGetValue(p, out int sc) ? sc : 0
                            })
                            .OrderByDescending(p => p.Score)
                            .ToList();

                        List<string> scoreStrings = new List<string>();
                        foreach (var p in sortedScores)
                        {
                            scoreStrings.Add($"{p.Name}:{p.Score}");
                        }

                        string leaderboardData = scoreStrings.Count > 0 ? string.Join("|", scoreStrings) : "EMPTY";
                        string lbPacket = $"LEADERBOARD:{leaderboardData}";


                        BroadcastToRoom(roomCode, lbPacket);
                        Log($"[GAME] Đã gửi Bảng Xếp Hạng: {lbPacket}");

                        await Task.Delay(5000);
                    }
                }

                BroadcastToRoom(roomCode, "GAME_OVER");
                Log($"[GAME] Phòng {roomCode} đã kết thúc ván chơi!");
            }
            catch (Exception ex)
            {
                Log($"[LỖI LOOP] {ex.Message} \n {ex.StackTrace}");
            }
        }

        private void UpdateClientDisconnect(string ip, string timeOut)
        {
            for (int i = 0; i < dgvClients.Rows.Count; i++)
            {
                if (dgvClients.Rows[i].Cells[2].Value.ToString() == ip && dgvClients.Rows[i].Cells[5].Value.ToString() == "Online")
                {
                    dgvClients.Rows[i].Cells[4].Value = timeOut;
                    dgvClients.Rows[i].Cells[5].Value = "Offline";
                    dgvClients.Rows[i].Cells[6].Value = "Đã ngắt kết nối";
                    dgvClients.Rows[i].DefaultCellStyle.ForeColor = Color.DimGray;
                    break;
                }
            }
        }

        private void Log(string message)
        {
            if (this.InvokeRequired)
            {
                this.Invoke(new Action<string>(Log), message);
                return;
            }
            txtLogs.AppendText($"[{DateTime.Now:HH:mm:ss.fff}] {message}\n");
            txtLogs.ScrollToCaret();
        }
        private void SendToClient(NetworkStream stream, string message)
        {
            try
            {
                byte[] data = System.Text.Encoding.UTF8.GetBytes(message + "\n");
                stream.Write(data, 0, data.Length);
            }
            catch (System.Exception ex)
            {
                Log($"[LỖI GỬI] {ex.Message}");
            }
        }
        private string GetUsernameByIP(string ip)
        {
            foreach (DataGridViewRow row in dgvClients.Rows)
            {
                if (row.Cells[2].Value.ToString() == ip && row.Cells[5].Value.ToString() == "Online")
                {
                    return row.Cells[1].Value.ToString();
                }
            }
            return "Unknown";
        }
    }
}

