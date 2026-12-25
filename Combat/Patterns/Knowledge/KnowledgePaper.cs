using Godot;

namespace BBT_STR.Combat.Patterns;

internal sealed partial class KnowledgeStage
{
    // One static UV grid. During the choice the real native controls stay in
    // the room. Only after contact do they become a texture for the folds.
    private static ArrayMesh Sheet(Vector2 extent)
    {
        const int nx = 54, ny = 74;
        var vertices = new Vector2[(nx + 1) * (ny + 1)];
        var uv = new Vector2[vertices.Length];
        var indices = new int[nx * ny * 6];
        int k = 0;
        for (int j = 0; j <= ny; j++)
            for (int i = 0; i <= nx; i++)
            {
                int p = i + j * (nx + 1);
                uv[p] = new Vector2(i / (float)nx, j / (float)ny);
                vertices[p] = uv[p] * extent;
                if (i == nx || j == ny) continue;
                indices[k++] = p; indices[k++] = p + 1; indices[k++] = p + nx + 1;
                indices[k++] = p + 1; indices[k++] = p + nx + 2; indices[k++] = p + nx + 1;
            }
        var mesh = new ArrayMesh();
        using var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = vertices;
        arrays[(int)Mesh.ArrayType.TexUV] = uv;
        arrays[(int)Mesh.ArrayType.Index] = indices;
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    private static readonly Lazy<Shader> FallShader = new(() => new Shader { Code = """
        shader_type canvas_item;
        render_mode unshaded;
        uniform vec2 sink;
        uniform float farthest;
        uniform float fall;
        uniform float flip;
        varying float light;
        varying float rim;

        void vertex() {
            vec2 v=VERTEX-sink;
            float r=length(v)/max(1.,farthest);
            float slope=UV.y+flip*.23*UV.x;
            float fold=sin(24.0*slope+UV.x*4.+sin(UV.y*10.)*1.2);
            float start=.3*r+.025*fold+.019*UV.x;
            float t=clamp((fall-start)/(.4+.26*r),0.,1.);
            float drop=t*t*(1.22-.22*t);
            float width=1.-smoothstep(.0,.97,drop);
            float force=sin(t*3.14159265);
            float angle=flip*(1.87*drop+force*(.17+.19*fold));
            float a=sin(angle);
            float b=cos(angle);
            vec2 pleat=vec2(v.x*(1.-.24*force),v.y*(1.-.79*force));
            pleat.y+=force*(fold*17.-v.x*.13*flip);
            pleat.x+=force*13.*fold;
            VERTEX=sink+mat2(vec2(b,a),vec2(-a,b))*pleat*width;
            light=1.+force*.51*fold-.6*drop;
            rim=force*force;
        }

        void fragment() {
            vec4 texel=texture(TEXTURE,UV);
            vec3 c=texel.rgb*light+vec3(.75,.24,.13)*rim*.4;
            COLOR=vec4(c,texel.a*(1.-smoothstep(.89,.995,fall)));
        }
        """ });
    private static readonly Lazy<Shader> KnitShader = new(() => new Shader { Code = """
        shader_type canvas_item;
        render_mode unshaded;
        uniform vec3 e0;
        uniform vec3 e1;
        uniform vec3 e2;
        uniform vec3 e3;
        uniform vec3 e4;
        uniform vec3 e5;
        float stitch(int colIndex) {
            vec3 e = colIndex < 9
                ? (colIndex < 3 ? e0 : (colIndex < 6 ? e1 : e2))
                : (colIndex < 12 ? e3 : (colIndex < 15 ? e4 : e5));
            return e[colIndex % 3];
        }
        uniform vec2 paper;
        uniform float phase;
        varying float frontier;
        varying float col;
        void vertex() {
            vec2 p=VERTEX-vec2(16.);
            float at=clamp(p.x/paper.x*18.-.5,0.,17.);
            int i=int(floor(at));
            float h=mix(stitch(i),stitch(min(17,i+1)),smoothstep(.0,1.,fract(at)));
            col=at;
            frontier=p.y-h;
            float stress=exp(-abs(frontier)/20.)*smoothstep(.01,.17,phase);
            VERTEX.x+=stress*(4.*sin(col*2.7+phase*18.)+cos(col*6.));
            VERTEX.y-=stress*(9.+5.*cos(phase*33.+col*3.2));
        }
        void fragment() {
            vec4 t=texture(TEXTURE,UV);
            float knots=cos(col*6.2831853+sin(col*12.56637)*.5);
            float loose=sin(col*38.1+phase*37.)*3.+cos(col*14.)*3.3;
            float d=frontier+knots*4.3+loose;
            vec3 yarn=mix(vec3(.23,.99,.52),vec3(.98,.15,.25),step(.0,sin(col*3.1415926+1.57)));
            float thread=(1.-smoothstep(.0,17.,d))*(.36+.59*pow(.5+.5*knots,4.));
            COLOR=vec4(mix(t.rgb,yarn,thread),t.a*smoothstep(-1.3,1.3,d));
        }
        """ });

    private float _fall;
    private void FoldLight()
    {
        if (_fall <= 0 || _fall >= 1) return;
        var center = P;
        var gain = Mathf.Sin(_fall * Mathf.Pi);
        var sign = _choice == 0 ? -1 : 1;
        for (int i = 0; i < 22; i++)
        {
            var v = Mathf.PosMod(_fall * 1.53f + Hash(i, 4), 1);
            var axis = Dir(i * 2.4f + v * sign * 1.65f);
            var radius = 19 + (1 - v) * (30 + 76 * Hash(i, 91));
            var pos = center + axis * radius;
            var tone = i % 3 == 0 ? Berry : Ivory;
            Line(_front, pos, pos - axis.Rotated(-sign * .45f) * v * 18, A(tone, .69f * gain * v), 1.25f);
        }
        Light(_front, center, 68, A(Berry, gain * .46f));
        if (_fall > .44f)
        {
            var q = (_fall - .44f) / .56f;
            _front.DrawArc(center, 18 + 29 * (1 - q), .25f, Mathf.Tau + .25f, 48, A(Ivory, .81f * Mathf.Sin(q * Mathf.Pi)), 1.6f, true);
        }
    }
}
