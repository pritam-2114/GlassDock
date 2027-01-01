using System;
namespace OpenDock {
class TestDock {
    static int passed;
    static void Check(bool expected,string label){if (!expected)throw new Exception(label); Console.WriteLine("PASS " + label);passed++;}
    static void Main(){
        bool wait;
        Check(DockMotion.AtEdge(0,146,1366,148) && DockMotion.AtEdge(1365,148,1366,148),"full edge and scaled pixels");
        Check(!DockMotion.AtEdge(-1,147,1366,148) && !DockMotion.AtEdge(1366,147,1366,148) && !DockMotion.AtEdge(100,149,1366,148),"adjacent monitors cannot trigger reveal");
        Check(!DockMotion.AtEdge(620,140,1366,148),"normal app hover stays hidden");
        Check(DockMotion.Conceal(true,false,false,false,1,out wait),"auto-hide on desktop");
        Check(DockMotion.Conceal(true,false,true,false,1,out wait),"auto-hide over app");
        Check(!DockMotion.Conceal(true,true,false,false,1,out wait),"desktop override");
        Check(DockMotion.Conceal(true,true,true,false,1,out wait),"override with visible app");
        Check(!DockMotion.Conceal(true,false,true,true,1,out wait),"hover / menu / drag / preview");
        Check(!DockMotion.Conceal(true,false,true,false,.12,out wait) && wait,"grace interval");
        Check(DockMotion.Conceal(true,false,true,false,.2,out wait) && !wait,"leave");
        Check(!DockMotion.Conceal(false,false,true,false,1,out wait),"pinned");
        Check(DockMotion.InReach(682,147,1366,148,340,1026,69),"bottom center");
        Check(DockMotion.InReach(15,147,1366,148,340,1026,69),"bottom left");
        Check(DockMotion.InReach(690,97,1366,148,340,1026,69),"move onto rising dock");
        Check(!DockMotion.InReach(2,100,1366,148,340,1026,69),"leave to side");
        Check(!DockMotion.InReach(690,50,1366,148,340,1026,69),"leave toward app");
        const double size=53, peak=100, radius=54*2.28;
        double strength=(peak-size)/(2*DockMotion.Spread(size/2,radius));
        double mid,scale;
        DockMotion.Project(450,size,450,radius,strength,out mid,out scale);
        Check(Math.Abs(mid-450)<.001 && Math.Abs(scale*size-peak)<.001,"peak stays centered and reaches requested size");
        Check(DockMotion.Lift(size*(scale-1))>6 && DockMotion.Lift(0)==0,"lift clears the resting row");
        DockMotion.Project(450,size,450,radius,0,out mid,out scale);
        Check(mid==450 && scale==1,"magnification disabled preserves layout");
        bool ordered=true, centered=true;
        for(int x=240;x<=990;x++){
            double end=double.NegativeInfinity;
            for(int i=0;i<12;i++){
                double anchor=300+54*i;
                DockMotion.Project(anchor,size,x,radius,strength,out mid,out scale);
                if(mid-size*scale/2<end || scale<.9999 || scale*size>peak+.001)ordered=false;
                if(Math.Abs(x-anchor)<=size/2 && Math.Abs(x-mid)>size*scale/2+.0001)centered=false;
                end=mid+size*scale/2;
            }
        }
        Check(ordered,"continuous sweep preserves gaps without overlaps");
        Check(centered,"moving pointer stays over intended icon");
        Check(DockMotion.Follow(double.NaN,456,.016)==456 && DockMotion.Follow(0,456,.016)>=450,"fast sweep tracks within six pixels");
        Check(DockMotion.Follow(456,456,.016)==456,"resting pointer settles");
        Console.WriteLine(passed+" checks passed");
    }
}}
