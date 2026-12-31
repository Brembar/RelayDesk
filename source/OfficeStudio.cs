using System.Windows;
using System.Windows.Media;
using static RelayDesk.View;
namespace RelayDesk;

// A small vector workstation for each agent. Charts are decorative monitor motifs.
internal static class OfficeArt {
    static readonly string[] Colours=[Mint,Blue,"C6ABF6","F5C37B","94DDE9","F4AFA1"];
    static readonly Dictionary<(int,string),DrawingImage> Cache=[];
    public static DrawingImage Seat(int seed,string status){
        int index=seed%Colours.Length;
        if(Cache.TryGetValue((index,status),out var icon))return icon;
        var group=new DrawingGroup();
        string accent=Colours[index];
        using(var d=group.Open()){
            void Shape(string fill,string path)=>d.DrawGeometry(Art(fill),null,Geometry.Parse(path));
            void Tile(string fill,double x,double y,double w,double h,double r=0)=>d.DrawRoundedRectangle(Art(fill),null,new(x,y,w,h),r,r);
            void Dot(string fill,double x,double y,double r,double ry=0)=>d.DrawEllipse(Art(fill),null,new(x,y),r,ry==0?r:ry);
            void Stroke(string fill,double width,string path)=>d.DrawGeometry(null,new Pen(Art(fill),width){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round},Geometry.Parse(path));
            Tile("00000000",0,0,230,110);
            Dot("78050F12",116,92,93,12);
            Tile("112322",36,64,155,30,4);
            Tile("365858",35,72,10,22,2);Tile("385958",179,72,10,22,2);
            Shape("385554","M24 66 L40 40 H184 L201 66 V76 H24Z");
            Shape("496D69","M24 66 L40 40 H184 L201 66Z");
            Shape("2A494A","M24 68 H201 V76 H24Z");
            Tile("71958B",26,67,172,1.4);
            for(int i=0;i<3;i++)Tile(i==0?accent:"436565",166+7*i,71,4,2,1);
            // Monitor stand, screen, glints, separate input deck.
            Tile("203938",97,44,42,6,2);Tile("688B87",112,28,11,19,1);
            Tile("708C8B",77,5,82,41,5);Tile("1C3137",77,6,82,40,5);
            Tile("0A1B20",81,9,74,33,3);
            if(status=="Working"){
                d.DrawEllipse(new RadialGradientBrush(Art("353ED89D").Color,Colors.Transparent),null,new(118,25),61,41);
                if(index%3==0){
                    for(int i=0;i<6;i++)Tile(i%2==0?accent:"83ADAC",88+(i%3)*5,14+i*4,15+(i*19)%30,2,1);
                    Tile(accent,136,34,6,2);
                }else{
                    Shape("394B63","M82 40 L97 22 L114 35 L132 18 L154 40Z");
                    Shape("466E68","M82 40 L102 31 L115 35 L126 27 L148 39Z");
                    Dot(accent,105,19,4);
                    Stroke(accent,1,"M88 13 H94 M88 13 V19 M149 37 H143 M149 37 V31");
                }
            }else if(status is "Queued" or "Waiting" or "Draft"){
                Dot("5E4931",118,25,12);Stroke(Gold,1.8,"M118 17 V25 L123 29");Dot(Gold,118,25,1.5);
            }else if(status=="Review"){
                Shape("FFB395","M117 13 L131 36 H104Z");Tile("482F31",116,21,3,8,1);Dot("482F31",117.5,32,1.5);
            }else if(status!="Off shift"){
                Stroke(accent,2.2,"M108 22 L101 27 L108 32 M126 22 L133 27 L126 32 M121 18 L114 35");
            }
            Tile("8CB1A7",146,43,6,1);
            Shape("162827","M94 53 H141 L146 62 H90Z");
            for(int r=0;r<2;r++)for(int j=0;j<10;j++)Tile("93B0A9",95+j*4.6-r,55+3*r,3,1.4);
            Dot("D1E3D9",155,57,4,5);Tile("416C67",154.5,53,1,3,1);
            // Mug and broad-leaf desk plant.
            Dot("264540",174,56,10,3);
            Tile("DBE6CF",168,42,11,14,3);Stroke("DBE6CF",2,"M178 46 C186 44 185 54 178 53");
            Dot("E8F0DE",173.5,43,5.5,2.4);Dot("724E3C",173.5,43,4,1.5);
            Dot("52203833",204,91,15,5);
            Shape("A9C8BB","M192 73 H215 L211 92 H196Z");Shape("739487","M205 73 H215 L211 92 H205Z");
            Dot("475851",204,74,11,3);
            Shape("49A789","M203 74 Q189 70 183 53 Q205 56 203 74");
            Shape("94C690","M204 75 Q190 62 202 44 Q210 54 204 75");
            Shape("62B698","M204 74 Q201 59 218 53 Q217 70 204 74");
            if(index%2==1){Dot("F3C486",218,53,3.2);Dot("F0AE98",202,44,2.6);}
            // Agent shell, visor and headphones.
            Tile("1A3336",38,36,38,43,12);Dot("840C191C",59,91,25,5);
            Tile("163336",52,70,7,19,2);Tile("163336",67,70,7,19,2);
            Tile("88B5A8",48,86,13,7,3);Tile("88B5A8",65,86,13,7,3);
            Tile(accent,45,44,35,34,10);
            Tile("213D40",50,48,25,27,8);Tile("4B6868",52,65,18,3,1.5);
            Tile(accent,57,56,10,4,2);
            Dot(accent,42,64,6,8);Dot(accent,82,60,6,7);
            Tile("D7E8DF",37,18,49,35,13);Tile("91ACA2",37,44,47,8,4);
            Tile("152D32",43,23,40,22,8);Tile(accent,51,30,4,8,2);Tile(accent,69,30,4,8,2);
            Stroke("243C45",4,"M35 35 Q32 10 58 11 Q87 9 88 34");
            Tile("354F53",31,27,9,18,4);Tile(accent,30,31,5,10,2);
            Tile("354F53",83,27,9,18,4);Tile(accent,88,31,5,10,2);
            if(index%3==0){Stroke("7DA394",2,"M44 16 L39 9");Dot(accent,38,7,3);}
            Stroke("41676A",2,"M33 39 Q34 51 53 48");Tile("1C393A",50,46,8,4,2);
        }
        icon=new DrawingImage(group);icon.Freeze();Cache[(index,status)]=icon;return icon;
    }
}

internal sealed class OfficeFloor(OfficeSeat[] seats,int columns,int selected):FrameworkElement{
    protected override void OnRender(DrawingContext dc){
        double w=ActualWidth,h=ActualHeight;
        if(w<1||h<1||seats.Length==0)return;
        var rows=(seats.Length+columns-1)/columns;
        for(double y=10;y<h;y+=17)for(double x=10;x<w;x+=17)dc.DrawEllipse(Art("365151"),null,new(x,y),.58,.58);
        var sw=w/columns;
        double joint=h/rows;
        int row=selected/columns;
        var anchor=new Point(sw*(selected%columns+.5),joint*(row+.5));
        var glow=new RadialGradientBrush(Art("28399B7B").Color,Colors.Transparent);
        dc.DrawEllipse(glow,null,anchor,sw*.55,joint*.61);
        // Reporting lines dock to the centre aisle. The chosen manager or report lights up.
        for(int i=0;i<seats.Length;i++){
            int boss=Array.FindIndex(seats,x=>x.Member.Id==seats[i].Member.ManagerId);
            if(boss<0||boss==i)continue;
            bool active=i==selected||boss==selected;
            var pen=new Pen(Art(active?"6EB69F":"345A54"),active?1.7:1.1);
            double vx=sw*(i%columns+.5),mx=sw*(boss%columns+.5);
            double y=rows==1?h-6:joint;
            double Left(int index)=>index/columns==0?joint-24:joint+24;
            dc.DrawLine(pen,new(vx,Left(i)),new(vx,y));dc.DrawLine(pen,new(vx,y),new(mx,y));dc.DrawLine(pen,new(mx,y),new(mx,Left(boss)));
            dc.DrawEllipse(pen.Brush,null,new(mx,y),3,3);
            dc.DrawEllipse(pen.Brush,null,new(vx,y),2,2);
        }
    }
}
