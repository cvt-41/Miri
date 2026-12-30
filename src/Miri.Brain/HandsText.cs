using System.Text.RegularExpressions;

namespace Miri.Brain;

/// <summary>Translates user-facing messages from Miri.Hands into Vietnamese; logs and the model keep the English.</summary>
internal static class HandsText
{
    private const string WontPrefix = "I won't do that: ";
    private const RegexOptions Opt = RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.Singleline;

    private static readonly (Regex Pattern, string Replacement)[] Vi =
    [
        // SafetyPolicy
        (new(@"\AThat's a password field\. I never touch passwords\.\z", Opt), "Đó là ô mật khẩu. Miri không bao giờ đụng tới mật khẩu đâu."),
        (new(@"\A(.+) is on my blocked list\.\z", Opt), "$1 nằm trong danh sách chặn của Miri."),
        (new(@"\AThis looks like a banking or payment window, so I won't touch it\.\z", Opt), "Cửa sổ này trông giống ngân hàng hoặc thanh toán nên Miri không đụng vào đâu."),
        (new(@"\AThat looks like a banking or payment app, so I won't touch it\.\z", Opt), "Ứng dụng này trông giống ngân hàng hoặc thanh toán nên Miri không đụng vào đâu."),
        (new(@"\AThat text looks like a password or secret key\. I won't type it\.\z", Opt), "Đoạn chữ đó trông giống mật khẩu hoặc khóa bí mật. Miri sẽ không gõ đâu."),
        (new(@"\AThis could be hard to undo \(""(.*)""\)\.\z", Opt), "Việc này có thể khó hoàn tác (\"$1\")."),
        (new(@"\ACtrl\+Enter usually sends or submits\.\z", Opt), "Ctrl+Enter thường sẽ gửi hoặc xác nhận ngay."),
        (new(@"\AAlt\+F4 closes the window and may lose work\.\z", Opt), "Alt+F4 sẽ đóng cửa sổ và có thể làm mất dữ liệu đang làm."),
        (new(@"\AEnter sends the message in this chat app\.\z", Opt), "Phím Enter sẽ gửi tin nhắn trong ứng dụng chat này."),
        (new(@"\AThe text contains a line break, which sends the message in this chat app\.\z", Opt), "Đoạn chữ có dấu xuống dòng, sẽ gửi tin nhắn luôn trong ứng dụng chat này."),
        (new(@"\ALooks harmless\.\z", Opt), "Trông có vẻ an toàn."),

        // UiaActionExecutor & KeyParser
        (new(@"\AThat window runs as admin, I can't touch it\z", Opt), "Cửa sổ đó chạy quyền quản trị nên Miri không đụng vào được."),
        (new(@"\AI don't have an action or a screen snapshot to work with\.\z", Opt), "Miri chưa có thao tác hay ảnh chụp màn hình nào để làm."),
        (new(@"\ACancelled\z", Opt), "Đã hủy."),
        (new(@"\AThat element is gone\. The screen probably changed, let me look again\.\z", Opt), "Phần tử đó không còn nữa. Chắc màn hình vừa thay đổi, để Miri nhìn lại nhé."),
        (new(@"\AThat control doesn't support this action\.\z", Opt), "Phần tử đó không hỗ trợ thao tác này."),
        (new(@"\AThe app didn't respond in time\.\z", Opt), "Ứng dụng không phản hồi kịp."),
        (new(@"\ASomething went wrong while doing that: (.+)\z", Opt), "Có lỗi xảy ra khi làm việc đó: $1"),
        (new(@"\APressed (.+)\.\z", Opt), "Đã nhấn $1."),
        (new(@"\AThat window is closed now\.\z", Opt), "Cửa sổ đó đóng mất rồi."),
        (new(@"\AI don't know how to do (.+)\.\z", Opt), "Miri chưa biết cách thực hiện $1."),
        (new(@"\AThere's no element \[(\d+)\] on the screen I looked at\.\z", Opt), "Không thấy phần tử [$1] trên màn hình Miri vừa xem."),
        (new(@"\AI can't find ""(.*)"" anymore\. The screen probably changed\.\z", Opt), "Miri không tìm thấy \"$1\" nữa. Chắc màn hình vừa thay đổi rồi."),
        (new(@"\AClick needs an element id\.\z", Opt), "Cần mã phần tử để bấm."),
        (new(@"\AClicked ""(.*)"" \(a dialog may have opened\)\.\z", Opt), "Đã bấm \"$1\" (có thể một hộp thoại vừa mở ra)."),
        (new(@"\AClicked ""(.*)""\.\z", Opt), "Đã bấm \"$1\"."),
        (new(@"\A""(.*)"" isn't visible, so I can't click it\.\z", Opt), "\"$1\" không hiện trên màn hình nên Miri không bấm được."),
        (new(@"\AI couldn't bring that window to the front\.\z", Opt), "Miri không đưa được cửa sổ đó lên phía trước."),
        (new(@"\ASomething else is covering that spot, so I didn't click\.\z", Opt), "Có thứ khác đang che chỗ đó nên Miri không bấm."),
        (new(@"\AThere's no text to type\.\z", Opt), "Không có chữ nào để gõ cả."),
        (new(@"\ATyped into ""(.*)""\.\z", Opt), "Đã gõ vào \"$1\"."),
        (new(@"\ATyped the text\.\z", Opt), "Đã gõ xong chữ rồi."),
        (new(@"\AI couldn't bring that window to the front, so I didn't type\.\z", Opt), "Miri không đưa được cửa sổ đó lên phía trước nên chưa gõ."),
        (new(@"\AThe window lost focus, so I stopped typing\.\z", Opt), "Cửa sổ bị mất tiêu điểm nên Miri dừng gõ rồi."),
        (new(@"\AI couldn't bring that window to the front, so I didn't press anything\.\z", Opt), "Miri không đưa được cửa sổ đó lên phía trước nên chưa nhấn phím nào."),
        (new(@"\AThe window lost focus, so I stopped pressing keys\.\z", Opt), "Cửa sổ bị mất tiêu điểm nên Miri dừng nhấn phím rồi."),
        (new(@"\ANo keys given\.\z", Opt), "Chưa có phím nào để nhấn."),
        (new(@"\AI don't know the key ""(.*)""\.\z", Opt), "Miri không biết phím \"$1\"."),
        (new(@"\AScroll amount is zero\.\z", Opt), "Số nấc cuộn bằng 0 rồi."),
        (new(@"\AScrolled down\.\z", Opt), "Đã cuộn xuống."),
        (new(@"\AScrolled up\.\z", Opt), "Đã cuộn lên."),
        (new(@"\AI can't see where to scroll\.\z", Opt), "Miri không thấy chỗ nào để cuộn."),
        (new(@"\ASomething else is covering that spot, so I didn't scroll\.\z", Opt), "Có thứ khác đang che chỗ đó nên Miri không cuộn."),
        (new(@"\AI can't find a window called ""(.+)""\.\z", Opt), "Miri không tìm thấy cửa sổ nào tên \"$1\"."),
        (new(@"\ASwitched to ""(.*)""\.\z", Opt), "Đã chuyển sang \"$1\"."),
        (new(@"\AWindows didn't let me bring ""(.*)"" to the front\.\z", Opt), "Windows không cho Miri đưa \"$1\" lên phía trước."),
        (new(@"\AWhich app should I open\?\z", Opt), "Bạn muốn Miri mở ứng dụng nào nè?"),
        (new(@"\AI only open apps by plain name, not paths or links\.\z", Opt), "Miri chỉ mở ứng dụng theo tên thường thôi, không mở đường dẫn hay liên kết đâu."),
        (new(@"\AI couldn't open ""(.+)""\.\z", Opt), "Miri không mở được \"$1\"."),
        (new(@"\AI found ""(.+)"" but couldn't start it\.\z", Opt), "Miri tìm thấy \"$1\" nhưng không khởi chạy được."),
        (new(@"\AI couldn't find an app called ""(.+)"" on this PC\. Did you mean (.+)\?\z", Opt), "Miri không tìm thấy ứng dụng nào tên \"$1\" trên máy này. Có phải ý bạn là $2 không?"),
        (new(@"\AI couldn't find an app called ""(.+)"" on this PC\.\z", Opt), "Miri không tìm thấy ứng dụng nào tên \"$1\" trên máy này."),
        (new(@"\AOpened (.+)\.\z", Opt), "Đã mở $1."),
    ];

    public static string In(Lang lang, string message)
    {
        if (lang != Lang.Vietnamese || string.IsNullOrEmpty(message)) return message;
        if (message.StartsWith(WontPrefix, StringComparison.Ordinal))
            return "Miri sẽ không làm việc này: " + In(lang, message[WontPrefix.Length..]);
        foreach (var (pattern, replacement) in Vi)
        {
            var m = pattern.Match(message);
            if (m.Success) return m.Result(replacement);
        }
        return message;
    }
}
