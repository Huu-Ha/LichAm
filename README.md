# Lịch âm Việt Nam

Lịch âm thay cho khay lịch của Windows 10 và Windows 11. Bấm vào đồng hồ trên thanh tác vụ là ra lịch có ngày âm, can chi, ngày hoàng đạo, tiết khí và giờ tốt.

**[Tải bản mới nhất](https://github.com/Huu-Ha/LichAm/releases/latest)**, chọn file `VN_LichAm.exe` ở mục Assets rồi bấm đúp là tự cài. Miễn phí, không quảng cáo, không cần quyền Admin.

| Lịch | Sự kiện của bạn |
|---|---|
| ![Lịch âm](docs/lich.png) | ![Danh sách sự kiện](docs/su-kien.png) |

## Tính năng

**Xem lịch**
- Icon số ngày âm nằm cạnh đồng hồ. Bấm vào đồng hồ hoặc icon là mở lịch, hoặc bấm phím Win+Alt+L.
- Đang xem video toàn màn hình, trình chiếu hay chơi game thì bấm vào góc đồng hồ không mở lịch, nút của chương trình đó vẫn bấm được bình thường.
- Phần đầu lịch hiện ngày âm, can chi, ngày hoàng đạo hoặc hắc đạo, tiết khí. Giờ tốt thu gọn một dòng, bấm vào dòng đó để xổ ra đủ.
- Mũi tên ‹ › ở góc trên phải để đổi tháng, ngày đang chọn đổi theo nên phần đầu luôn cho biết đang xem tháng nào. Nút "Hôm nay" ở góc dưới phải lưới ngày để về hôm nay, đang xem ngày khác thì nút có màu nhấn (bấm ô ngày lớn hoặc phím Home cũng được).
- Dòng thời tiết hiện tại có hình vẽ, nhiệt độ, độ ẩm, khả năng mưa. Bấm vào để xem biểu đồ 24 giờ tới và dự báo 7 ngày. Lần đầu bấm để chọn nơi. Số liệu của [Open-Meteo](https://open-meteo.com) (CC BY 4.0). Không cần thì chọn "Không hiện thời tiết" ở mục "Nơi xem thời tiết" trong menu chuột phải.
- Dưới giờ tốt là tối đa 6 dòng (giờ tốt xổ ra thì 5), mỗi ngày lễ hoặc sự kiện một dòng, xếp từ gần đến xa: của ngày đang chọn, các ngày trong 45 ngày tới, và Tết. Mỗi dòng có ngày và còn bao nhiêu ngày. Màn hình thấp thì ít dòng hơn.
- Tháng có Tết, Trung thu hay Giáng sinh thì sau lưới ngày có hình rất mờ (cành mai, trăng, cây thông). Ngày đã qua chữ nhạt hơn. Ngày lễ, sự kiện trong 7 ngày tới ghi số ngày bằng màu nhấn.
- Ô ngày có gạch xanh lá là ngày hoàng đạo, chấm cam là ngày lễ, chấm xanh dương là sự kiện bạn tự thêm.
- Lăn chuột hoặc bấm PageUp, PageDown để đổi tháng, phím mũi tên để chọn ngày, Home để về hôm nay.
- Màu lịch theo chế độ sáng, tối và màu nhấn của Windows.

**Ngày giỗ, sinh nhật, việc cần nhớ**
- Bấm "Thêm sự kiện" ở chân lịch (hoặc Ctrl+N) rồi gõ ngày: `15/8` hoặc `15/8/2027`, chọn âm hay dương lịch. Lịch hiện ngay ngày âm, ngày dương tương ứng.
- Ngày ở gần thì bấm đúp vào ô ngày trên lịch, ngày được điền sẵn.
- Sự kiện lặp lại hằng năm hoặc chỉ một lần. Mỗi ngày chương trình nhắc một lần các sự kiện sắp tới, nhắc trước bao nhiêu ngày thì bạn tự chọn.
- Giỗ rơi vào tháng nhuận thì tính vào tháng thường. Giỗ ngày 30 mà năm đó tháng thiếu thì tính vào ngày 29.
- Nhắc trước một ngày và đúng ngày mùng 1, ngày rằm. Không cần thì bỏ dấu ở "Nhắc trước mùng 1 và rằm" trong menu chuột phải.
- Bấm "Xuất ra lịch..." trong hộp Sự kiện để lưu file `.ics`, nhập vào Google Calendar (Cài đặt > Nhập và xuất) thì điện thoại cũng hiện và nhắc. Ngày âm lịch được tính sẵn 10 năm.

**Dùng hai máy**
- Bấm chuột phải vào icon số ngày âm, chọn "Đồng bộ sự kiện qua OneDrive" trên từng máy, cùng một tài khoản OneDrive. Danh sách của các máy được gộp lại, sau đó sửa ở máy nào máy kia cũng có. Danh sách chung là file `LichAm_su_kien.txt` ở ngay ngoài cùng OneDrive, đừng xoá hay đổi tên file này. Các máy nên cùng dùng bản 1.7.4 trở lên.

**Đổi ngày**
- Đổi ngày âm sang dương và ngược lại, có chọn tháng nhuận.

**Tự báo bản mới**
- Mỗi ngày chương trình hỏi GitHub một lần. Có bản mới thì hiện thông báo cạnh đồng hồ, chân lịch có thêm nút "Cập nhật ngay" và menu chuột phải có dòng "Cập nhật lên bản ...". Nút ở lại đến khi cập nhật xong. Bấm vào là tải và cài, sự kiện và cài đặt giữ nguyên.
- Muốn kiểm tra ngay thì bấm chuột phải vào icon số ngày âm, chọn "Kiểm tra bản mới". Không muốn được báo thì bỏ dấu ở "Tự báo bản mới".

Âm lịch tính theo thuật toán thiên văn của Hồ Ngọc Đức, múi giờ Việt Nam. Ngày hoàng đạo tính theo tháng âm lịch như phần lớn lịch vạn niên. Với việc lớn như khởi công, động thổ, bạn nên đối chiếu thêm với người xem ngày.

## Cài đặt

1. Tải file `VN_LichAm.exe` ở mục [Releases](https://github.com/Huu-Ha/LichAm/releases/latest).
2. Bấm đúp vào file vừa tải. Chương trình tự cài rồi chạy, file tải về xoá được.

Chương trình được chép vào `%LOCALAPPDATA%\Programs\VN_LichAm`, có lối tắt ở menu Start và Desktop, tự chạy khi mở máy. Không cần quyền Admin, không cần cài thêm .NET.

Sự kiện lưu ở `%APPDATA%\VN_LichAm\su_kien.txt`. Gỡ cài đặt ở Settings > Apps (tìm "Lịch âm Việt Nam"), danh sách sự kiện vẫn được giữ lại.

Từ bản 1.3, chương trình tự báo và tự cập nhật. Máy đang dùng bản 1.2 trở về trước thì tải bản mới cài đè một lần, sau đó không phải cài tay nữa.

## Hỏi đáp

**Windows báo "Windows protected your PC" khi cài?**
Chương trình chưa mua chữ ký số nên SmartScreen cảnh báo. Bấm "More info" rồi "Run anyway".

**Không thấy icon số ngày âm cạnh đồng hồ?**
Windows 11 thường giấu icon mới vào nhóm ẩn, là mũi tên ^ cạnh đồng hồ. Bấm vào mũi tên rồi kéo icon số ngày âm ra thanh tác vụ để lúc nào cũng thấy.

**Dùng chương trình thay thanh tác vụ (Dock của rustyfiles, Smooth...) thì bấm đồng hồ không ra lịch âm?**
Các chương trình này ẩn thanh tác vụ của Windows và vẽ đồng hồ riêng, Lịch âm không bắt được cú bấm vào đồng hồ đó. Icon số ngày âm vẫn nằm trong khay của chương trình đó (với Smooth thì ghim icon ra thanh ở Cài đặt › Bar › Tray icons): bấm vào icon là mở lịch, lịch hiện ngay trên thanh. Phím Win+Alt+L vẫn dùng được. Từ bản 1.7.5 chương trình báo một lần khi thấy thanh tác vụ Windows bị thay.

**Dùng mod MacOS Style Dock của Windhawk?**
Mod này giữ thanh tác vụ thật và cho khay đồng hồ trượt ra ở góc phải dưới. Từ bản 2.5, đưa chuột vào góc cho khay trượt ra rồi bấm đồng hồ là mở lịch âm. Nếu bấm ngay lúc khay vừa trượt ra, khay lịch của Windows có thể chớp lên rồi tự đóng khi lịch âm mở.

**Đổi máy có mất danh sách ngày giỗ không?**
Không mất nếu bạn chép file `%APPDATA%\VN_LichAm\su_kien.txt` sang máy mới.

## Build từ mã nguồn

Chạy `build.ps1` để biên dịch `VN_LichAm.exe` bằng trình biên dịch C# có sẵn trong Windows (.NET Framework 4). Mỗi bản phát hành trên GitHub chỉ kèm file `VN_LichAm.exe`: người dùng bấm đúp là cài, phần tự cập nhật cũng tải file này. Kiểm thử nằm trong `tests\`. GitHub Actions tự biên dịch và chạy kiểm thử trên Windows mỗi lần đẩy lên nhánh `main` hoặc mở PR. Muốn phát hành thì tăng số phiên bản trong `src\AssemblyInfo.cs` rồi gộp vào `main`: GitHub tự tạo bản phát hành `v<phiên bản>` kèm `VN_LichAm.exe`, nội dung lấy từ lời nhắn của lần gộp. Không tăng số phiên bản thì không phát hành. Bản phát hành tạo tay trên trang GitHub mà chưa có file thì cũng được tự gắn file.

| Thư mục | Nội dung |
|---|---|
| `src\LunarCore.cs` | Tính âm lịch, can chi, đổi ngày âm dương |
| `src\Almanac.cs` | Ngày hoàng đạo, hắc đạo, giờ hoàng đạo, 24 tiết khí |
| `src\Holidays.cs` | Ngày lễ dương lịch và âm lịch |
| `src\Events.cs`, `src\EventsForm.cs` | Sự kiện của người dùng và nhắc ngày |
| `src\CalendarForm.cs`, `src\ConvertForm.cs`, `src\Theme.cs` | Giao diện lịch, đổi ngày, màu theo Windows |
| `src\Weather.cs` | Tải thời tiết từ Open-Meteo, vẽ hình thời tiết |
| `src\ClockHook.cs`, `src\TrayApp.cs` | Bắt cú bấm vào đồng hồ, icon ở khay hệ thống |
| `src\Updater.cs` | Hỏi GitHub bản mới, tải `VN_LichAm.exe` và thay file đang chạy |
| `src\Installer.cs` | Tự cài khi bấm đúp file tải về, gỡ cài đặt từ Settings > Apps |
| `tests\` | Kiểm thử phần tính âm lịch và phần cập nhật |
| `src\app.ico`, `src\app.svg` | Icon chương trình và bản vẽ gốc |
| `docs\` | Ảnh chụp giao diện cho trang này |

## Giấy phép

Lịch âm Việt Nam phát hành theo giấy phép [MIT](LICENSE). Bạn được dùng, sửa và chia sẻ lại mã nguồn, kể cả cho việc thương mại, miễn là giữ lại dòng ghi tên tác giả và nội dung giấy phép.
