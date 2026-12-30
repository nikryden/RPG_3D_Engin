// Vertex shaders. SDL_GPU puts vertex storage buffers in space0 and uniforms in space1.
cbuffer View : register(b0, space1)
{
    row_major float4x4 ViewProjection;
    float4 RayRight, RayUp, RayForward; // for the sky
    uint FirstInstance;
};

struct Placement { row_major float4x4 world; };
StructuredBuffer<Placement> Placements : register(t0, space0);

struct Varyings
{
    float4 clip : SV_Position;
    float3 position : TEXCOORD0; // in the world
    float3 normal : TEXCOORD1;
    float3 local : TEXCOORD2;    // in the model, so patterns move along with it
    float4 paint : TEXCOORD3;    // on the ground: earth, rock, sand, meadow
};

Varyings SurfaceVertex(float3 position : TEXCOORD0, float3 normal : TEXCOORD1, float4 paint : TEXCOORD2, uint instance : SV_InstanceID)
{
    float4x4 world = Placements[FirstInstance + instance].world;
    Varyings o;
    o.position = mul(float4(position, 1), world).xyz;
    o.normal = mul(normal, (float3x3)world);
    o.local = position;
    o.paint = paint;
    o.clip = mul(float4(o.position, 1), ViewProjection);
    return o;
}

float4 ShadowVertex(float3 position : TEXCOORD0, float3 normal : TEXCOORD1, uint instance : SV_InstanceID) : SV_Position
{
    return mul(mul(float4(position, 1), Placements[FirstInstance + instance].world), ViewProjection);
}

struct SkyVaryings { float4 clip : SV_Position; float3 ray : TEXCOORD0; };

SkyVaryings SkyVertex(uint id : SV_VertexID)
{
    float2 corner = float2(id == 1 ? 3 : -1, id == 2 ? 3 : -1); // one triangle that covers the screen
    SkyVaryings o;
    o.clip = float4(corner, 1, 1);
    o.ray = RayForward.xyz + corner.x * RayRight.xyz + corner.y * RayUp.xyz;
    return o;
}
