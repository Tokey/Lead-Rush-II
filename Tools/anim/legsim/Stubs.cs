using System;
using System.Collections.Generic;
namespace UnityEngine {
  public struct Vector2 { public float x,y; public Vector2(float a,float b){x=a;y=b;}
    public float magnitude=>MathF.Sqrt(x*x+y*y); public float sqrMagnitude=>x*x+y*y; public static Vector2 zero=>default;
    public static Vector2 operator-(Vector2 a,Vector2 b)=>new(a.x-b.x,a.y-b.y); public static Vector2 operator+(Vector2 a,Vector2 b)=>new(a.x+b.x,a.y+b.y);
    public static Vector2 operator*(Vector2 a,float s)=>new(a.x*s,a.y*s);
    public static Vector2 Lerp(Vector2 a,Vector2 b,float t)=>a+(b-a)*Math.Clamp(t,0,1);
    public static Vector2 ClampMagnitude(Vector2 v,float m)=>v.magnitude>m?v*(m/v.magnitude):v; }
  public struct Vector3 { public static bool operator ==(Vector3 a,Vector3 b)=>a.x==b.x&&a.y==b.y&&a.z==b.z; public static bool operator !=(Vector3 a,Vector3 b)=>!(a==b); public override bool Equals(object o)=>o is Vector3 v&&v==this; public override int GetHashCode()=>0; public float x,y,z; public Vector3(float a,float b,float c){x=a;y=b;z=c;}
    public float magnitude=>MathF.Sqrt(x*x+y*y+z*z); public float sqrMagnitude=>x*x+y*y+z*z;
    public Vector3 normalized { get { var m=magnitude; return m>1e-5f?this/m:zero; } }
    public static Vector3 zero=>default; public static Vector3 up=>new(0,1,0); public static Vector3 down=>new(0,-1,0); public static Vector3 forward=>new(0,0,1); public static Vector3 right=>new(1,0,0);
    public static Vector3 operator+(Vector3 a,Vector3 b)=>new(a.x+b.x,a.y+b.y,a.z+b.z); public static Vector3 operator-(Vector3 a,Vector3 b)=>new(a.x-b.x,a.y-b.y,a.z-b.z);
    public static Vector3 operator-(Vector3 a)=>new(-a.x,-a.y,-a.z);
    public static Vector3 operator*(Vector3 a,float s)=>new(a.x*s,a.y*s,a.z*s); public static Vector3 operator*(float s,Vector3 a)=>a*s; public static Vector3 operator/(Vector3 a,float s)=>a*(1f/s);
    public static float Dot(Vector3 a,Vector3 b)=>a.x*b.x+a.y*b.y+a.z*b.z;
    public static Vector3 Cross(Vector3 a,Vector3 b)=>new(a.y*b.z-a.z*b.y,a.z*b.x-a.x*b.z,a.x*b.y-a.y*b.x);
    public static float Distance(Vector3 a,Vector3 b)=>(a-b).magnitude;
    public static Vector3 ProjectOnPlane(Vector3 v,Vector3 n){var d=Dot(n,n); return d<1e-9f?v:v-n*(Dot(v,n)/d);}
    public static Vector3 ClampMagnitude(Vector3 v,float m)=>v.magnitude>m?v*(m/v.magnitude):v;
    public static Vector3 Scale(Vector3 a,Vector3 b)=>new(a.x*b.x,a.y*b.y,a.z*b.z);
    public static Vector3 Lerp(Vector3 a,Vector3 b,float t)=>a+(b-a)*Math.Clamp(t,0,1); }
  public struct Vector4 { public float x,y,z; public static implicit operator Vector3(Vector4 v)=>new(v.x,v.y,v.z); }
  public struct Quaternion { public float x,y,z,w; public Quaternion(float a,float b,float c,float d){x=a;y=b;z=c;w=d;}
    public static Quaternion identity=>new(0,0,0,1);
    public static Quaternion operator*(Quaternion a,Quaternion b)=>new(a.w*b.x+a.x*b.w+a.y*b.z-a.z*b.y, a.w*b.y-a.x*b.z+a.y*b.w+a.z*b.x, a.w*b.z+a.x*b.y-a.y*b.x+a.z*b.w, a.w*b.w-a.x*b.x-a.y*b.y-a.z*b.z);
    public static Vector3 operator*(Quaternion q,Vector3 v){var u=new Vector3(q.x,q.y,q.z); var t=Vector3.Cross(u,v)*2f; return v+t*q.w+Vector3.Cross(u,t);}
    public static Quaternion Inverse(Quaternion q)=>new(-q.x,-q.y,-q.z,q.w);
    public static Quaternion AngleAxis(float deg,Vector3 a){a=a.normalized; var h=deg*MathF.PI/360f; var s=MathF.Sin(h); return new(a.x*s,a.y*s,a.z*s,MathF.Cos(h));}
    public static Quaternion Euler(float x,float y,float z)=>AngleAxis(y,Vector3.up)*AngleAxis(x,Vector3.right)*AngleAxis(z,Vector3.forward);
    public static Quaternion LookRotation(Vector3 f,Vector3 up){f=f.normalized; var r=Vector3.Cross(up,f).normalized; var u=Vector3.Cross(f,r);
      float m00=r.x,m01=u.x,m02=f.x,m10=r.y,m11=u.y,m12=f.y,m20=r.z,m21=u.z,m22=f.z,tr=m00+m11+m22; Quaternion q;
      if(tr>0){var s=MathF.Sqrt(tr+1)*2; q=new((m21-m12)/s,(m02-m20)/s,(m10-m01)/s,s/4);}
      else if(m00>m11&&m00>m22){var s=MathF.Sqrt(1+m00-m11-m22)*2; q=new(s/4,(m01+m10)/s,(m02+m20)/s,(m21-m12)/s);}
      else if(m11>m22){var s=MathF.Sqrt(1+m11-m00-m22)*2; q=new((m01+m10)/s,s/4,(m12+m21)/s,(m02-m20)/s);}
      else {var s=MathF.Sqrt(1+m22-m00-m11)*2; q=new((m02+m20)/s,(m12+m21)/s,s/4,(m10-m01)/s);} return q; }
    public static float Angle(Quaternion a,Quaternion b){var d=Math.Min(1f,Math.Abs(a.x*b.x+a.y*b.y+a.z*b.z+a.w*b.w)); return MathF.Acos(d)*360f/MathF.PI;}
    public static Quaternion Slerp(Quaternion a,Quaternion b,float t){var d=a.x*b.x+a.y*b.y+a.z*b.z+a.w*b.w; if(d<0){b=new(-b.x,-b.y,-b.z,-b.w);d=-d;}
      float wa=1-t,wb=t; if(d<0.9995f){var th=MathF.Acos(d); wa=MathF.Sin((1-t)*th)/MathF.Sin(th); wb=MathF.Sin(t*th)/MathF.Sin(th);} 
      var q=new Quaternion(a.x*wa+b.x*wb,a.y*wa+b.y*wb,a.z*wa+b.z*wb,a.w*wa+b.w*wb); var n=MathF.Sqrt(q.x*q.x+q.y*q.y+q.z*q.z+q.w*q.w); return new(q.x/n,q.y/n,q.z/n,q.w/n);} }
  public struct Matrix4x4 { public Vector3 p; public Quaternion rotation; public Matrix4x4 inverse { get { var i=Quaternion.Inverse(rotation); return new Matrix4x4{p=-(i*p),rotation=i}; } } public Vector4 GetColumn(int c)=>new(){x=p.x,y=p.y,z=p.z}; }
  public static class Mathf { public static float SmoothStep(float a,float b,float t){ t=Clamp01(t); return a+(b-a)*t*t*(3f-2f*t); } public const float PI=MathF.PI, Rad2Deg=180f/MathF.PI, Deg2Rad=MathF.PI/180f;
    public static float Min(float a,float b)=>MathF.Min(a,b); public static float Max(float a,float b)=>MathF.Max(a,b); public static int Min(int a,int b)=>Math.Min(a,b); public static int Max(int a,int b)=>Math.Max(a,b);
    public static float Abs(float a)=>MathF.Abs(a); public static int Abs(int a)=>Math.Abs(a); public static float Sqrt(float a)=>MathF.Sqrt(a); public static int FloorToInt(float a)=>(int)MathF.Floor(a); public static float Sin(float a)=>MathF.Sin(a); public static float Cos(float a)=>MathF.Cos(a);
    public static float Exp(float a)=>MathF.Exp(a); public static float Pow(float a,float b)=>MathF.Pow(a,b); public static float Atan2(float a,float b)=>MathF.Atan2(a,b); public static float Sign(float a)=>a>=0?1:-1;
    public static float Clamp(float v,float a,float b)=>v<a?a:v>b?b:v; public static int Clamp(int v,int a,int b)=>v<a?a:v>b?b:v; public static float Clamp01(float v)=>Clamp(v,0,1);
    public static float Lerp(float a,float b,float t)=>a+(b-a)*Clamp01(t);
    public static int RoundToInt(float a)=>(int)MathF.Round(a);
    public static float DeltaAngle(float a,float b){var d=(b-a)%360f; if(d<0)d+=360; if(d>180)d-=360; return d;}
    public static float MoveTowards(float a,float b,float d)=>MathF.Abs(b-a)<=d?b:a+MathF.Sign(b-a)*d; }
  public class Object { public string name="s"; }
  public class GameObject:Object { public List<object> parts=new(); public T AddComponent<T>() where T:Component,new(){var c=new T(); c.gameObject=this; parts.Add(c); return c;} }
  public class Component:Object { public GameObject gameObject; public Transform transform;
    public T GetComponent<T>()=>default; public bool TryGetComponent<T>(out T c){c=default; return false;} }
  public class MonoBehaviour:Component { public bool enabled=true; }
  public class Transform { public bool IsChildOf(Transform t){for(var p=this;p!=null;p=p.parent) if(p==t) return true; return false;} public Transform parent; public Vector3 localPosition; public Quaternion localRotation=Quaternion.identity;
    public Quaternion rotation { get=>parent==null?localRotation:parent.rotation*localRotation; set=>localRotation=parent==null?value:Quaternion.Inverse(parent.rotation)*value; }
    public Vector3 position { get=>parent==null?localPosition:parent.position+parent.rotation*localPosition; set=>localPosition=parent==null?value:Quaternion.Inverse(parent.rotation)*(value-parent.position); }
    public void GetPositionAndRotation(out Vector3 p,out Quaternion r){p=position;r=rotation;} public void SetPositionAndRotation(Vector3 p,Quaternion r){rotation=r;position=p;}
    public void GetLocalPositionAndRotation(out Vector3 p,out Quaternion r){p=localPosition;r=localRotation;} public void SetLocalPositionAndRotation(Vector3 p,Quaternion r){localPosition=p;localRotation=r;} }
  public class Mesh { public bool isReadable=false; public Vector3[] vertices; public Matrix4x4[] bindposes; }
  public class SkinnedMeshRenderer { public Mesh sharedMesh; public Transform[] bones; }
  public class Animator { public Dictionary<HumanBodyBones,Transform> b=new(); }
  public enum HumanBodyBones { Hips,Spine,Chest,UpperChest,Neck,Head,LeftUpperLeg,RightUpperLeg,LeftLowerLeg,RightLowerLeg,LeftFoot,RightFoot,LeftToes,RightToes }
  public struct RaycastHit { public Vector3 point, normal; }
  public enum QueryTriggerInteraction { Ignore }
  public static class Physics { public static bool Raycast(Vector3 o,Vector3 d,out RaycastHit h,float len,int mask,QueryTriggerInteraction q){h=new RaycastHit{point=new Vector3(o.x,0,o.z),normal=Vector3.up}; return o.y>0&&o.y<=len;} }
  public static class Time { public static float time; public static float deltaTime=1f/60f; public static int frameCount; }
  public static class Debug { public static void LogWarning(string s)=>Console.WriteLine(s); public static void LogException(Exception e)=>Console.WriteLine(e); }
  public class TextAsset { public byte[] bytes; }
  public static class Resources { public static string Dir1,Dir2; public static T Load<T>(string n) where T:class { var p=n.EndsWith("clips")?Dir2:Dir1; return (p!=null&&System.IO.File.Exists(p))?(T)(object)new TextAsset{bytes=System.IO.File.ReadAllBytes(p)}:null; } public static void UnloadAsset(object o){} }
  public class DefaultExecutionOrder:Attribute{ public DefaultExecutionOrder(int i){} } public class DisallowMultipleComponent:Attribute{}
}
namespace LR2.Core {
  public static class LR2Layers { public const int GroundMask=1, PlayerClip=11; }
  public static class LR2Anim { public static bool MoveFlow=true, Stairs=true; }
  public static class LR2RunFlags { public static bool HasFlag(string f)=>false; public static float HipBias; public static float Number(string f,float fallback)=>f=="-lr2HipBias"?HipBias:fallback; }
}
namespace LR2.World {
  using UnityEngine;
  /// <summary>One straight flight that goes up +z, with the same answers as the game's LR2Stairs.TryTread.</summary>
  public static class LR2Stairs {
    public static bool On(Vector3 p,out float a){ a=0f; return Present&&p.z>Z0-0.6f&&p.z<Z0+Run+0.6f; }
    public static bool Present; public static float Z0, Rise, Run; public static int Steps;
    public static float Line(float z)=>Present?Rise*Math.Clamp((z-Z0)/Run,0f,1f):0f;
    /// <summary>Where the game's capsule is over this flight: above the line of the noses by the ramp's box and its own round foot
    /// (measured in the film of 12-24: 18 cm on a 34 degree flight).</summary>
    public static float Ride(float z){ if(!Present) return 0f; float slope=Rise/Run, c=MathF.Sqrt(1f+slope*slope);
      return Math.Clamp((z-Z0)*slope+0.02f+0.05f*c+0.35f*(c-1f)+0.02f,0.02f,Rise+0.02f); }
    public static bool TryFlight(Vector3 p,out Vector3 bottom,out Vector3 dir,out float rise,out float run,out int steps){
      bottom=new Vector3(0,0,Z0); dir=Vector3.forward; rise=Rise; run=Run; steps=Steps; float s=p.z-Z0;
      return Present&&s>-0.6f&&s<Run+0.6f&&MathF.Abs(p.y-Ride(p.z))<0.35f; }
    public static bool TryTread(Vector3 p,out float top,out float treadCentreS,out Vector3 dir,out float riser,out float tread){
      top=treadCentreS=riser=tread=0; dir=default; float s=p.z-Z0;
      if(!Present||s<0||s>Run||Math.Abs(p.y-Rise*s/Run)>=0.6f) return false;
      tread=Run/Steps; riser=Rise/Steps; int step=Math.Clamp((int)MathF.Floor(s/tread),0,Steps-1);
      top=(step+1)*riser; treadCentreS=(step+0.5f)*tread-s; dir=Vector3.forward; return true; }
  }
}
namespace LR2.AI { public class BotController { public bool IsDistantOffscreenThrottled=>false; } }
namespace LR2.Characters {
  using UnityEngine;
  public enum SoldierStance { Standing, Crouching, Prone }
  public enum SoldierMoveState { Idle, Walking, Sprinting, Sliding, InAir, Mantling, Rolling }
  public enum LandGrade { None, Soft, Heavy }
  public static class LR2FallCurves { public static float Length(LandGrade g, float drop) => 0f; }
  public class SoldierMovement { public bool IsGrounded=>State!=SoldierMoveState.InAir; public enum Drive { Frame, Commands, External } public Drive DriveMode; public SoldierStance Stance; public SoldierMoveState State; public bool StepsDown, SmoothSliding, SlideRising, SlideStandsUp, IsMoving, IsAimingSlowdown, HeavyLanding; public float LandAge, LandHeight; public LandGrade LandGrade; public Vector3 Velocity; }
  public class SoldierController { public bool IsLocalPlayer; public EyeStub ViewCamera; public SoldierMovement Movement=new(); public Animator Animator=new(); public float Yaw; public bool IsDead,IsProning,IsCrouching; public List<SkinnedMeshRenderer> skins=new(); public T[] GetComponentsInChildren<T>(bool b)=>(T[])(object)skins.ToArray(); }
  public class EyeStub { public Transform transform; }
  public class LR2BodyRest:Component { public LR2Legs Legs; }
  public class LR2SlidePose { public bool Active=>false; }
  public static class RetargetProxy { public static void Solve(Transform a,Transform b,Transform c,Vector3 at,Quaternion turn,float w){} }
  public static class LR2Bones { public static Transform Get(Animator a,HumanBodyBones b)=>a.b.TryGetValue(b,out var t)?t:null; }
}
