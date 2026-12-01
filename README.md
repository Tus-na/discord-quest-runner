# Discord Quest Runner

Công cụ siêu nhẹ trên Windows giúp giả lập tiến trình game để hoàn thành các nhiệm vụ **Discord Quest** mà không cần tải toàn bộ dữ liệu game nặng.

> **Disclaimer:** Dự án này chỉ phục vụ mục đích học tập và thử nghiệm. Công cụ chỉ tạo một cửa sổ đồng hồ đếm ngược cục bộ trên hệ điều hành và không can thiệp hay sửa đổi client Discord. Người dùng tự chịu trách nhiệm tuân thủ Điều khoản dịch vụ (ToS) của Discord.

## Cách sử dụng

1. Bấm **Code** → **Download ZIP** (hoặc `git clone`) nhánh `main` về máy Windows và giải nén.
2. Mở đúp file **`run-quest.bat`** lần đầu để tự biên dịch ra **`QuestManager.exe`** và mở giao diện **Discord Quest Manager**. Từ các lần sau bạn có thể mở đúp thẳng **`QuestManager.exe`** (không cần `.bat` hay cửa sổ terminal).
3. Trên giao diện **Discord Quest Manager**:
   - Tự động kiểm tra và mở Discord nếu chưa chạy (hoặc bấm **Open Discord / Quests**).
   - Gõ tên game của Quest (tìm kiếm C# siêu nhanh, hỗ trợ viết tắt như `lol`, `hsr`, `zzz` và gợi ý gần đúng):
     - Chọn file `.exe` và số phút (mặc định `15`), bấm **Start Quest (Background)** để chạy ngầm hoàn toàn (không hiện cửa sổ đồng hồ con).
   - Theo dõi các tiến trình đang chạy ở danh sách bên dưới và bấm **End Task** / **End All** để dừng bất cứ lúc nào mà không cần mở Task Manager.

### Chạy nhanh bằng PowerShell
```powershell
.\scripts\run-quest.ps1 -Game "Valorant" -Minutes 15
```
Tham số hỗ trợ:
- `-Game "<tên>"`: Tìm nhanh theo tên game.
- `-Minutes <số>`: Số phút đếm ngược (mặc định `15`).
- `-Refresh`: Tải lại dữ liệu mới nhất từ Discord `detectable` API (thay vì dùng cache 6 giờ).
- `-ListOnly`: Chỉ liệt kê kết quả tìm kiếm mà không chạy đồng hồ.

## Cơ chế hoạt động & Bảo mật

- Tra cứu danh sách game công khai từ Discord API (`https://discord.com/api/v9/applications/detectable`) kết hợp dữ liệu dự phòng từ [`games.json`](games.json).
- Tự động biên dịch file mã nguồn mở [`src/timer.cs`](src/timer.cs) bằng `csc.exe` có sẵn trên Windows (.NET Framework 4.x), không phụ thuộc thư viện ngoài.
- Tự tạo đúng cấu trúc thư mục + file `.exe` trong `%TEMP%\discord-quest-runner`, không kết nối tới token tài khoản Discord, không sửa đổi client Discord.
