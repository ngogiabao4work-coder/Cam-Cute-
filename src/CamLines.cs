using System;
using System.Collections.Generic;

namespace CamWidget {
public sealed partial class Cam {
    // Shuffle once per round. Don't start the new round with the previous ending.
    sealed class Rotation {
        readonly int[] order;
        int remaining,previous=-1;
        public Rotation(int size){
            order=new int[size];
            for(int i=0;i<size;i++)order[i]=i;
        }
        public int Next(Random rng){
            if(remaining==0){
                for(int i=order.Length-1;i>0;i--){
                    int j=rng.Next(i+1);
                    int temp=order[i];order[i]=order[j];order[j]=temp;
                }
                int last=order.Length-1;
                if(order[last]==previous && last>0){
                    int j=rng.Next(last);
                    order[last]=order[j];order[j]=previous;
                }
                remaining=order.Length;
            }
            previous=order[--remaining];
            return previous;
        }
    }

    static readonly string[] Cheers={
        "Em làm đi, Cam cổ vũ cho!",
        "Từng chút một cũng tính mà ♥",
        "Cam bé xíu, mà tin em nhiều lắm!",
        "Bí quá thì mình thử cách khác nha.",
        "Cho em mượn một ít can đảm nè ♥",
        "Cam ngồi đây làm cùng em nha.",
        "Làm một chút rồi mình nghỉ nha!",
        "Cứ viết nháp đi, mình sửa sau.",
        "Hôm nay chậm một chút cũng được.",
        "Tặng em một cái ôm bé xíu ♥",
        "Việc khó mình chia nhỏ ra nha.",
        "Em có cả đội cổ vũ nè. Mỗi Cam thôi!",
        "Em lo ý tưởng, Cam lo vỗ tay!",
        "Hít vô… thở ra… rồi, mình thử lại.",
        "Cam để dành cái ngôi sao này cho em ★",
        "Cho Cam ngồi ké lúc em nghĩ nha.",
        "Gõ một dòng thôi cũng là bắt đầu rồi!",
        "Một bước của em bằng mười bước chân Cam á.",
        "Em cứ làm từ từ, Cam có mang ghế.",
        "Gửi em chút nắng. Hơi màu cam nha!",
        "Kẹt chỗ nào, kể Cam nghe thử coi.",
        "Để dành phần khó lát nữa cũng được.",
        "Đập tay cái nào! Cam với lên nè!",
        "Bản nháp được quyền hơi lộn xộn mà.",
        "Có Cam trực góc màn hình cho em rồi.",
        "Mỏi thì tựa vô Cam… nhẹ thôi nha!",
        "Em thử trước đi, Cam đếm một hai ba.",
        "Cam xin phép tự hào về em một xíu.",
        "Nè, một vé nghỉ giải lao miễn phí ♥",
        "Thả lỏng vai chút nha. Cam làm mẫu nè.",
        "Hôm nay em muốn bắt đầu từ đâu?",
        "Chỗ này khó thiệt. Mình gỡ từng nút nha.",
        "Em mà cười là Cam được thưởng đó!",
        "Tặng em một cái gật đầu thiệt mạnh.",
        "Mình làm tới dấu chấm tiếp theo nha.",
        "Em nghỉ một nhịp, Cam giữ chỗ cho.",
        "Có một cục cam đang đứng về phe em.",
        "Chưa ưng thì sửa. Cam cũng tập nháy mắt mãi.",
        "Cam mang theo cả túi kiên nhẫn nè.",
        "Ngồi gần em là Cam vui rồi.",
        "Cố lên một xíu. Xíu thôi nha!",
        "Cam tin em. Ký tên bằng hai má hồng ♥"
    };
    readonly Rotation cheerOrder=new Rotation(Cheers.Length);

    static readonly string[][] SmallTalk={
        new[]{
            "Khuya rồi, ngủ sớm nha…","Mắt Cam díp lại rồi nè","Mai mình làm tiếp nha ♥","Cú đêm hả?",
            "Cam nhắm một mắt canh đêm nha.","Gối của em đang tìm em đó.",
            "Suỵt… mấy cái phím ngủ rồi.","Cam đếm cừu tới con thứ… oáp."
        },
        new[]{
            "Chào buổi sáng! ☀","Hôm nay làm gì vui ta?","Cam mang nắng tới nè ☀","Ăn sáng chưa đó?",
            "Cam vừa khởi động. Còn ngáp chút xíu.",
            "Sáng nay Cam dậy bằng chân trái. Cả hai luôn!",
            "Cà phê của em, ca hát của Cam ♪","Vươn vai cùng Cam hông?"
        },
        new[]{
            "Đói bụng quá…","Ăn trưa chưa đó?","Cơm tấm hông?","Trưa rồi nghỉ xíu đi",
            "Cam xin miếng trứng ở mép dĩa nha.",
            "Nghe bụng Cam đánh trống chưa?","Tới giờ nạp cơm cho bộ não rồi!",
            "Cơm xong cho Cam mượn góc này ngủ nha."
        },
        new[]{
            "Mỗi lần một việc thôi nha!","Uống nước đi em ơi","Cam tin em làm được ♥","Đứng dậy vươn vai đi~",
            "Cam đang nghĩ… nghĩ coi ăn gì.","Có ai đặt một ly trà đào hông?",
            "Nãy giờ Cam tập huýt sáo. Phùuu!","Em gõ chữ nghe như mưa rơi á."
        },
        new[]{
            "Chiều rồi, nghỉ mắt xíu nha","Hôm nay mệt hông?","Hoàng hôn đẹp ghê",
            "Bầu trời mượn màu của Cam rồi!","Mình ngó ra xa một chút nha.",
            "Sắp tới ca trực của đom đóm.","Thử đoán tối nay ăn gì đi em."
        },
        new[]{
            "Tối rồi, chơi xíu đi!","♪ la la la ♪","Cam thích buổi tối ghê ★","Hôm nay em giỏi lắm!",
            "Trăng lên chưa ta? Cam thấp quá.","Đố em đếm được hết sao trong mắt Cam.",
            "Cam trực ca tối bằng một cái bánh.","Để Cam kể chuyện cười cho em nha?"
        }
    };
    readonly Dictionary<int,Rotation> chatterOrder=new Dictionary<int,Rotation>();
    string Chatter(int hour){
        int period;
        if(hour>=23 || hour<5)period=0;
        else if(hour<10)period=1;
        else if(hour>=11 && hour<13)period=2;
        else if(hour<17)period=3;
        else if(hour<19)period=4;
        else period=5;
        var lines=SmallTalk[period];
        Rotation order;
        if(!chatterOrder.TryGetValue(period,out order)){
            order=new Rotation(lines.Length);
            chatterOrder.Add(period,order);
        }
        return lines[order.Next(random)];
    }
}
}
