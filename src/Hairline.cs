using System;
using System.Numerics;
using System.Text;

namespace KlsShaderHair;

// Bind-space contour. The low three bits choose a silhouette, the next
// five set its height and asymmetry. No time, camera or frame dependence.
internal static class Hairline
{
    // Midpoint height, corner drop, centre peak depth and temple recession.
    private static readonly Vector4[] Profiles = {
        new(18.805f, .26f, .015f, .015f), // round
        new(18.755f, .09f, .005f, .015f), // straight
        new(18.828f, .24f, .143f, .035f), // widow's peak
        new(18.775f, .15f, .040f, .185f), // M
        new(18.905f, .31f, .010f, .035f), // bell
        new(18.865f, .14f, .060f, .235f)  // receding
    };

    public static int Choose(bool female, float shape, float detail)
    {
        // Art weights, not population estimates. All five shapes occur on both rigs.
        int kind = female ? (shape<.32f ? 0 : shape<.54f ? 1 : shape<.74f ? 2 : shape<.85f ? 3 : 4)
                          : (shape<.13f ? 0 : shape<.42f ? 1 : shape<.59f ? 2 : shape<.91f ? 3 : 4);
        return kind + 8*Math.Clamp((int)(detail*32f),0,31);
    }
    public static int Resolve(int code, ShaderHairStyle style) =>
        style==ShaderHairStyle.MaleReceding ? (code & ~7) | 5 : code;

    private static float Smooth(float lo,float hi,float value)
    {
        float t=Math.Clamp((value-lo)/(hi-lo),0f,1f);
        return t*t*(3f-2f*t);
    }

    public static float Height(int code,bool female,float signedAngle)
    {
        Vector4 p=Profiles[code & 7];
        int v=code>>3;
        float tilt=(v/4-3.5f)*.009f;
        float a=MathF.Abs(signedAngle-tilt*72f);
        float line=p.X+(v%4-1.5f)*.025f+(female?0f:.145f);
        line-=p.Y*Smooth(8f,59f,a)+p.Z*(1f-Smooth(0f,19f,a));
        line+=p.W*Smooth(10f,35f,a)*(1f-Smooth(39f,64f,a));
        line+=tilt*Math.Clamp(signedAngle/32f,-1f,1f);
        return float.Lerp(line,18.18f+(female?0f:.145f),Smooth(48f,84f,MathF.Abs(signedAngle)));
    }

    // Skin follows the top of the ear, then drops behind the lobe.
    // Place the roots on that arc in bind space, separately for each rig.
    public static Vector3 FitSide(Vector3 p, bool female, float seed,float pad)
    {
        float cx=female?-.035f:-.045f, shift=female?0f:.145f;
        float y=p.Y-shift;
        if(MathF.Abs(p.X-cx)<.49f || y>18.66f || p.Z>.57f || p.Z<-.61f) return p;
        float z=p.Z;
        if(y<18.13f && z<-.10f)
        {
            // Behind the ear, pull away from the jaw instead of projecting
            // forward onto the outer ear when sampling the head field.
            z=MathF.Min(z,-.39f-.09f*seed-.085f*Smooth(0,.55f,17.92f-y));
        }
        float line=18.205f+.275f*Smooth(.12f,.53f,z)
            -.81f*Smooth(.20f,.45f,-z)+.068f*(seed-.5f);
        y=MathF.Max(y,line);
        if(y==p.Y-shift && z==p.Z) return p;
        var pos=new Vector3(p.X,y+shift,z);
        return StrandGroom.ProjectSdf(female,pos,.016f+pad);
    }

    // Move along a meridian of the actual head. Preserve spacing behind
    // the edge instead of collapsing the first several rows into one row.
    public static Vector3 Fit(GuideRoot root, bool female, int code,float pad)
    {
        Vector3 p=root.Pos;
        float x=p.X-(female?-.035f:-.045f), z=p.Z-.16f;
        if(z<=0) return p;
        float angle=MathF.Atan2(x,z)*(180f/MathF.PI), az=MathF.Abs(angle);
        if(az>=74f) return p;
        float old=18.718f+(female?0f:.145f)-.080f*Smooth(0,42,az)-.24f*Smooth(48,69,az);
        float depth=MathF.Max(0,p.Y-old);
        float influence=(1-Smooth(.04f,.48f,depth))*(1-Smooth(55,74,az));
        if(influence<=0) return p;
        float target=Height(code,female,angle)+depth+.004f+.042f*(root.Rand-.5f);
        p.Y=float.Lerp(p.Y,target,influence);
        Vector3 radial=Vector3.Normalize(new Vector3(x,0,z));
        float gap=.018f+pad;
        for(int i=0;i<3;i++)
        {
            float d=StrandGroom.SampleSdf(female,p,out Vector3 normal);
            float slope=MathF.Max(.32f,Vector3.Dot(normal,radial));
            p+=radial*Math.Clamp((gap-d)/slope,-.16f,.16f);
        }
        return StrandGroom.ProjectSdf(female,p,gap,2);
    }

    // Same contour in the native material and the local WebGL viewer.
    // Inputs: signed angle in degrees, sex flag and the packed profile code.
    public static readonly string Shader = BuildShader();
    private static string BuildShader()
    {
        var s=new StringBuilder("int hlKind = hlCode & 7;\nvec4 hl;\n");
        for(int i=0;i<Profiles.Length;i++)
        {
            Vector4 p=Profiles[i];
            s.Append(i==0?"":"else ");
            if(i<Profiles.Length-1) s.Append($"if (hlKind == {i}) ");
            s.Append(FormattableString.Invariant($"hl=vec4({p.X},{p.Y},{p.Z},{p.W});\n"));
        }
        return s.ToString()+"""
            int hlV=hlCode >> 3;
            float hlTilt=(float(hlV/4)-3.5)*.009;
            float hlA=abs(hlSigned-hlTilt*72.);
            float hlY=hl.x+(float(hlV%4)-1.5)*.025+hlMale*.145;
            hlY-=hl.y*smoothstep(8.,59.,hlA)+hl.z*(1.-smoothstep(0.,19.,hlA));
            hlY+=hl.w*smoothstep(10.,35.,hlA)*(1.-smoothstep(39.,64.,hlA));
            hlY+=hlTilt*clamp(hlSigned/32.,-1.,1.);
            hlY=mix(hlY,18.18+hlMale*.145,smoothstep(48.,84.,abs(hlSigned)));
            """;
    }
}
