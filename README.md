# Discord Quest Runner

Công cụ siêu nhẹ trên Windows giúp giả lập tiến trình game để hoàn thành các nhiệm vụ **Discord Quest** mà không cần tải toàn bộ dữ liệu game nặng.

> **Disclaimer:** Dự án này chỉ phục vụ mục đích học tập và thử nghiệm. Công cụ chỉ tạo một cửa sổ đồng hồ đếm ngược cục bộ trên hệ điều hành và không can thiệp hay sửa đổi client Discord. Người dùng tự chịu trách nhiệm tuân thủ Điều khoản dịch vụ (ToS) của Discord.

## Cách sử dụng

1. Bấm **Code** → **Download ZIP** (hoặc `git clone`) nhánh `main` về máy Windows và giải nén.
2. Mở đúp file **`run-quest.bat`** (hoặc chạy `.\scripts\run-quest.ps1` bằng PowerShell).
3. Gõ tên game của Quest (hỗ trợ **Live Autocomplete**, viết tắt như `lol`, `hsr`, `zzz`, và gợi ý gần đúng khi gõ sai chính tả):
   - Dùng phím `↑` / `↓` để chọn game, `Tab` để điền tên, `Enter` để xác nhận.
   - Chọn file `.exe` (nếu game có nhiều đường dẫn) và nhập số phút đếm ngược (mặc định `15`).
4. Một cửa sổ đồng hồ nhỏ (`220x110 px`) sẽ hiện ra, tự động đóng khi hết giờ và tự dọn sạch thư mục tạm trong `%TEMP%` (bạn cũng có thể bấm `X` để tắt sớm bất cứ lúc nào).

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
