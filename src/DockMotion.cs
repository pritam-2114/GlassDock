using System;

namespace OpenDock
{
    internal static class DockMotion
    {
        // Expand a continuous strip around the cursor. Mapping both edges
        // of each icon keeps the gaps positive, even halfway between icons.
        internal static double Spread(double distance,double radius)
        {
            double u=Math.Min(Math.Abs(distance),radius);
            return Math.Sign(distance)*.5*(u+radius/Math.PI*Math.Sin(Math.PI*u/radius));
        }

        internal static void Project(double center,double width,double pointer,double radius,double amount,
                                     out double midpoint,out double scale)
        {
            if(amount<=0 || width<.01){midpoint=center;scale=1;return;}
            double d=center-pointer;
            double a=amount*Spread(d-width/2,radius), b=amount*Spread(d+width/2,radius);
            midpoint=center+(a+b)/2;
            scale=1+(b-a)/width;
        }

        internal static double Follow(double current,double target,double dt)
        {
            if(double.IsNaN(current))return target;
            double lag=(target-current)*Math.Exp(-88*dt);
            return Math.Abs(lag)<.15 ? target : target-Math.Max(-6,Math.Min(6,lag));
        }

        internal static double Lift(double growth)
        {
            return Math.Min(9,Math.Max(0,growth)*.16);
        }

        // Use the final hit area during the slide so the pointer can move up
        // from the screen edge before the icons finish moving.
        internal static bool AtEdge(double x, double y, double width, double height)
        {
            return width > 0 && height > 0 && x >= 0 && x < width && y >= height - 3 && y <= height;
        }

        internal static bool InReach(double x, double y, double width, double height,
                                     double left, double right, double depth)
        {
            if (x < 0 || x >= width || y > height + 1) return false;
            return y >= height - 3 || (x >= left - 4 && x <= right + 4 && y >= height - depth);
        }

        internal static bool Conceal(bool auto, bool keepDesktop, bool app, bool engaged,
                                     double sinceExit, out bool waiting)
        {
            bool canHide = auto && (!keepDesktop || app) && !engaged;
            waiting = canHide && sinceExit < 0.18;
            return canHide && !waiting;
        }
    }
}
