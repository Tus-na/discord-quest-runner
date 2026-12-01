# Discord Quest Runner

Công cụ siêu nhẹ trên Windows giúp giả lập tiến trình game để hoàn thành các nhiệm vụ **Discord Quest** mà không cần tải toàn bộ dữ liệu game nặng.

> **Disclaimer:** Dự án này chỉ phục vụ mục đích học tập và thử nghiệm. Công cụ chỉ tạo một cửa sổ đồng hồ đếm ngược cục bộ trên hệ điều hành và không can thiệp hay sửa đổi client Discord. Người dùng tự chịu trách nhiệm tuân thủ Điều khoản dịch vụ (ToS) của Discord.

## Cách sử dụng

### Cách 1: Tải file `QuestManager.exe` (Khuyên dùng - 1 file duy nhất)
1. Vào mục [**Releases**](../../releases/latest) và tải file **`QuestManager.exe`**.
2. Mở đúp **`QuestManager.exe`** (giao diện sẽ tự mở và có nút **Open Discord / Quests**).
3. Gõ tên game của Quest vào ô tìm kiếm (hỗ trợ tìm nhanh, viết tắt như `lol`, `hsr`, `zzz`, và gợi ý gần đúng khi gõ sai).
4. Chọn file `.exe` tương ứng, giữ mặc định **20 phút** (hoặc chỉnh lại) rồi bấm chạy:
   - Cửa sổ `Quest Timer` tự thu nhỏ xuống taskbar để Discord nhận diện mà không che màn hình.
   - Theo dõi tiến trình đang chạy ngay trong danh sách, có nút **End Task** / **End All**.
   - Task chạy xong hoặc bị dừng sẽ tự xóa khỏi danh sách; khi cần dọn thư mục `%TEMP%\discord-quest-runner\Games`, bấm **Clean Games**.

### Cách 2: Chạy từ mã nguồn
1. Bấm **Code** → **Download ZIP** (hoặc `git clone`) nhánh `main` và giải nén.
2. Mở đúp **`run-quest.bat`** (tự biên dịch `QuestManager.exe` bằng `csc.exe` có sẵn trên Windows và chạy), hoặc dùng CLI PowerShell:
   ```powershell
   .\scripts\run-quest.ps1 -Game "Valorant" -Minutes 20
   ```

## Cơ chế hoạt động & Bảo mật

- Tra cứu danh sách game công khai từ Discord API (`https://discord.com/api/v9/applications/detectable`) kết hợp dữ liệu dự phòng từ [`games.json`](games.json).
- File `QuestManager.exe` trong mỗi bản Release được biên dịch tự động trực tiếp từ [`src/QuestManager.cs`](src/QuestManager.cs) qua **GitHub Actions** trên máy chủ Windows của GitHub.
- Không đọc token tài khoản Discord, không sửa đổi client Discord.
