// Test the real formatters, in independent CLR processes. Nothing starts
// Unity or loads a card. Only synthetic DTOs reach MessagePack.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Xml;

internal static class SceneRecords {
    static string[] roots;
    static Type codec, editor, item;
    static Assembly Resolve(object _, ResolveEventArgs args) {
        var name=new AssemblyName(args.Name).Name;
        if(name!=Path.GetFileName(name))return null;
        foreach(var root in roots){
            var file=Path.Combine(root,name+".dll");
            if(File.Exists(file))return Assembly.LoadFrom(file);
        }
        return null;
    }
    static MethodInfo Formatter(string op,Type t) {
        var f=codec.GetMethods().Single(m=>m.Name==op && m.IsGenericMethodDefinition &&
            m.GetParameters().Length==1 && (op=="Serialize" ? m.ReturnType==typeof(byte[]) :
                m.GetParameters()[0].ParameterType==typeof(byte[])));
        return f.MakeGenericMethod(t);
    }
    static object Row(string name,params object[] pairs) {
        var t=editor.GetNestedType(name);
        var v=FormatterServices.GetUninitializedObject(t);
        t.GetField("ID").SetValue(v,1042);
        for(int i=0;i<pairs.Length;i+=2) {
            var f=t.GetField((string)pairs[i]);
            var ft=Nullable.GetUnderlyingType(f.FieldType)??f.FieldType;
            var val=pairs[i+1];
            if(ft.IsEnum)val=Enum.ToObject(ft,val);
            else if(ft.FullName=="UnityEngine.Vector2")val=Activator.CreateInstance(ft,new object[]{.25f,(float)val});
            else if(ft.FullName=="UnityEngine.Color")val=Activator.CreateInstance(ft,new object[]{.2f,.3f,(float)val,.7f});
            f.SetValue(v,val);
        }
        return v;
    }
    static object Rows(params object[] list) {
        var t=typeof(List<>).MakeGenericType(list[0].GetType());
        var result=(IList)Activator.CreateInstance(t);
        foreach(var r in list)result.Add(r);
        return result;
    }
    static object Resolver(XmlElement input,int sequence) {
        var row=Activator.CreateInstance(item);
        var values=new Dictionary<string,object>{
            {"GUID",input.GetAttribute("guid")},{"Slot",int.Parse(input.GetAttribute("slot"))},
            {"LocalSlot",100086000+sequence},{"ResolveItem",true},
            {"Group",int.Parse(input.GetAttribute("group"))},{"Category",int.Parse(input.GetAttribute("category"))},
            {"DicKey",1040+sequence},{"ObjectOrder",sequence},{"Author","tomTom"},{"Name",input.GetAttribute("name")},{"Website",""}
        };
        foreach(var p in values)item.GetProperty(p.Key).SetValue(row,p.Value,null);
        return row;
    }
    static Dictionary<string,object> Fixtures(string contract) {
        var floats=new List<object>();
        foreach(var sample in new[]{"m_PlanarReflectionControl/PlanarPlaneGroup/7","m_PlanarReflectionControl/PlanarFar/21.75",
            "m_a_TomReflectionProbe512/ProbeCapturePreset/1","m_ScreenReflectionControl/ScreenReflectionSteps/96",
            "Road/PlanarReflectionWeight/0.8","Road/PlanarReflectionGroup/7","Road/SSRWeight/0.65",
            "Road/ProbeWeight/0.25","Road/SkyWeight/0.3","Road/CoatWeight/0.95","Hair/HairFrontMode/2"}) {
            var f=sample.Split('/');
            floats.Add(Row("MaterialFloatProperty","MaterialName",f[0],"Property",f[1],"Value",f[2],"ValueOriginal","0"));
        }
        var result=new Dictionary<string,object>{
            {"MaterialFloatPropertyList",Rows(floats.ToArray())},
            {"MaterialColorPropertyList",Rows(Row("MaterialColorProperty","MaterialName","Road","Property","BaseColor","Value",.9f,"ValueOriginal",.1f))},
            {"MaterialNamePropertyList",Rows(Row("MaterialNameProperty","MaterialName","All Rain","Renderer","Rain selector","Value","Front rainfall","ValueOriginal","All Rain"))},
            {"MaterialCopyList",Rows(Row("MaterialCopy","MaterialName","Road","MaterialCopyName","Road_copy"))},
            {"MaterialKeywordPropertyList",Rows(Row("MaterialKeywordProperty","MaterialName","Road","Property","_TOM_ENV_CONTROLS","Value",true,"ValueOriginal",false))},
            {"MaterialTexturePropertyList",Rows(Row("MaterialTextureProperty","MaterialName","Road","Property","PlanarReflectionMask",
                "TexID",209,"Offset",.125f,"OffsetOriginal",0f,"Scale",.7f,"ScaleOriginal",1f))},
            {"MaterialShaderList",Rows(Row("MaterialShader","MaterialName","Road","ShaderName","tom/BSDF","ShaderNameOriginal","Standard","RenderQueue",2000),
                Row("MaterialShader","MaterialName","Hair","ShaderName","tom/HairX","ShaderNameOriginal","Standard","RenderQueue",2475))},
            {"RendererPropertyList",Rows(Row("RendererProperty","RendererName","Rain selector","Property",1,"Value","1","ValueOriginal","0"))},
            {"ProjectorPropertyList",Rows(Row("ProjectorProperty","ProjectorName","Projector","Property",1,"Value","1","ValueOriginal","0"))},
            {"TextureDictionary",new Dictionary<int,byte[]>{{209,new byte[]{0,1,2,253,254,255}}}},
            {"TextureDictionaryShared",new Dictionary<int,string>{{209,"fixture"}}},
            {"SharedTextureBytes",new Dictionary<string,byte[]>{{"fixture",new byte[]{0,1,2,253,254,255}}}}
        };
        var data=new XmlDocument {XmlResolver=null};
        data.Load(contract);
        int index=0;
        foreach(XmlElement entry in data.SelectNodes("/fixture/item")) {
            var key="StudioResolveInfo-"+entry.GetAttribute("guid")+"-"+entry.GetAttribute("slot");
            result.Add(key,Resolver(entry,++index));
        }
        if(index!=8)throw new InvalidDataException("Studio items");
        int fields=0,shaders=0;
        foreach(XmlElement s in data.SelectNodes("/fixture/Shader")) {
            int id=2000+(++shaders);
            string label=s.GetAttribute("Asset");
            ((IList)result["MaterialShaderList"]).Add(Row("MaterialShader","ID",id,"MaterialName",label,
                "ShaderName",s.GetAttribute("Name"),"ShaderNameOriginal","Standard"));
            foreach(XmlElement p in s.SelectNodes("./Property")) {
                string name=p.GetAttribute("Name");
                switch(p.GetAttribute("Type")) {
                    case "Float":
                        ((IList)result["MaterialFloatPropertyList"]).Add(Row("MaterialFloatProperty",
                            "ID",id,"MaterialName",label,"Property",name,"Value","0.625","ValueOriginal","1"));
                        break;
                    case "Color":
                        ((IList)result["MaterialColorPropertyList"]).Add(Row("MaterialColorProperty",
                            "ID",id,"MaterialName",label,"Property",name,"Value",.625f,"ValueOriginal",.5f));
                        break;
                    case "Texture":
                        ((IList)result["MaterialTexturePropertyList"]).Add(Row("MaterialTextureProperty",
                            "ID",id,"MaterialName",label,"Property",name,"TexID",209,
                            "Offset",.125f,"OffsetOriginal",0f,"Scale",.875f,"ScaleOriginal",1f));
                        break;
                    default: throw new InvalidDataException(name);
                }
                fields++;
            }
        }
        if(shaders!=29 || fields!=2764)throw new InvalidDataException("ME declarations");
        Console.WriteLine("ME {0} shaders / {1} fields; Sideloader {2} objects",shaders,fields,index);
        return result;
    }
    static bool Same(object a,object b) {
        if(a==null || b==null)return a==b;
        if(a.GetType()!=b.GetType())return false;
        if(a is IList){
            IList left=(IList)a,right=(IList)b;
            return left.Count==right.Count && Enumerable.Range(0,left.Count).All(i=>Same(left[i],right[i]));
        }
        if(a is IDictionary){
            var left=(IDictionary)a;var right=(IDictionary)b;
            foreach(var key in left.Keys)if(!right.Contains(key)||!Same(left[key],right[key]))return false;
            return left.Count==right.Count;
        }
        if(a.GetType()==item)return item.GetProperties().Where(p=>p.GetCustomAttributesData().Any(x=>x.Constructor.DeclaringType.Name=="KeyAttribute"))
            .All(p=>Same(p.GetValue(a,null),p.GetValue(b,null)));
        if(a.GetType().DeclaringType==editor)return a.GetType().GetFields().All(f=>Same(f.GetValue(a),f.GetValue(b)));
        return a.Equals(b);
    }

    // Studio writes a dictionary of PluginData, not a concatenation of DTOs.
    // Sideloader stores a list of per-item byte arrays; the object formatter
    // returns Object[] on read. ME stores the individual lists as binary fields.
    static void Envelope(Type pd,Dictionary<string,byte[]> blocks,string input,string dest) {
        const string ME="com.deathweasel.bepinex.materialeditor";
        const string SID="com.bepis.sideloader.universalautoresolver";
        var root=typeof(Dictionary<,>).MakeGenericType(typeof(string),pd);
        var dict=(IDictionary)Activator.CreateInstance(root);
        var me=Activator.CreateInstance(pd);
        pd.GetField("version").SetValue(me,1);
        var control=Activator.CreateInstance(pd);
        var values=pd.GetField("data");
        var scene=(IDictionary)values.GetValue(me);
        var info=(IDictionary)values.GetValue(control);
        var items=new List<byte[]>();
        foreach(var kv in blocks){
            if(kv.Key.StartsWith("StudioResolveInfo-"))items.Add(kv.Value);
            else if(kv.Key!="TextureDictionaryShared" && kv.Key!="SharedTextureBytes")scene.Add(kv.Key,kv.Value);
        }
        if(scene.Count!=10 || items.Count!=8)throw new InvalidDataException("Scene sample size");
        info.Add("itemInfo",items);
        dict.Add(ME,me);dict.Add(SID,control);
        var write=Formatter("Serialize",root);
        const string name="ExtendedScene.mpk";
        var bytes=input=="-"?(byte[])write.Invoke(null,new object[]{dict}):File.ReadAllBytes(Path.Combine(input,name));
        var copy=(IDictionary)Formatter("Deserialize",root).Invoke(null,new object[]{bytes});
        var applied=(IDictionary)values.GetValue(copy[ME]);
        var savedItems=(IList)((IDictionary)values.GetValue(copy[SID]))["itemInfo"];
        if(copy.Count!=2 || (int)pd.GetField("version").GetValue(copy[ME])!=1 || !Same(scene,applied) ||
           savedItems.Count!=items.Count || !Enumerable.Range(0,items.Count).All(i=>Same(items[i],savedItems[i])))
            throw new InvalidDataException("Scene envelope does not match");
        var encoded=(byte[])write.Invoke(null,new object[]{copy});
        if(!encoded.SequenceEqual(bytes))throw new InvalidDataException("Scene envelope binary drift");
        using(var output=File.Open(Path.Combine(dest,name),FileMode.CreateNew,FileAccess.Write))output.Write(encoded,0,encoded.Length);
        Console.WriteLine("ExtendedScene ME v1: {0} fields; UAR: {1} rows; {2} bytes match=True",scene.Count,savedItems.Count,encoded.Length);
    }

    static int Main(string[] args) {
        if(args.Length!=5 || !(args[0]=="KKS" || args[0]=="KK"))return 2;
        string host=args[0],game=args[1],input=args[2],outDir=args[3];
        var be=Path.Combine(game,"BepInEx");
        var plugins=Path.Combine(be,"plugins");
        roots=new[]{Path.Combine(game,"CharaStudio_Data","Managed"),Path.Combine(be,"core"),
            plugins,Path.Combine(plugins,host+"_Plugins"),Path.Combine(plugins,host+"_BepisPlugins")};
        AppDomain.CurrentDomain.AssemblyResolve+=Resolve;
        try {
            var pass=Assembly.LoadFrom(Path.Combine(roots[0],"Assembly-CSharp-firstpass.dll"));
            codec=pass.GetType("MessagePack.MessagePackSerializer",true);
            editor=Assembly.LoadFrom(Path.Combine(roots[3],host+"_MaterialEditor.dll")).GetType("KK_Plugins.MaterialEditor.SceneController",true);
            item=Assembly.LoadFrom(Path.Combine(roots[4],host=="KK"?"Sideloader.dll":"KKS_Sideloader.dll")).GetType("Sideloader.AutoResolver.StudioResolveInfo",true);
            var data=Fixtures(args[4]);
            var blocks=new Dictionary<string,byte[]>();
            int exact=0;
            foreach(var pair in data) {
                var file=pair.Key+".mpk";
                var t=pair.Value.GetType();
                var write=Formatter("Serialize",t);
                var bytes=input=="-"?(byte[])write.Invoke(null,new[]{pair.Value}):File.ReadAllBytes(Path.Combine(input,file));
                var decoded=Formatter("Deserialize",t).Invoke(null,new object[]{bytes});
                if(!Same(pair.Value,decoded))throw new InvalidDataException("Value drift: "+pair.Key);
                var encoded=(byte[])write.Invoke(null,new[]{decoded});
                if(encoded.SequenceEqual(bytes))exact++;
                blocks.Add(pair.Key,encoded);
                using(var output=File.Open(Path.Combine(outDir,file),FileMode.CreateNew,FileAccess.Write))output.Write(encoded,0,encoded.Length);
                Console.WriteLine("{0} {1} {2} bytes match={3}",host,pair.Key,encoded.Length,encoded.SequenceEqual(bytes));
            }
            if(exact!=data.Count)throw new InvalidDataException("MessagePack encoding drift");
            var ext=Assembly.LoadFrom(Path.Combine(roots[4],host=="KK"?"ExtensibleSaveFormat.dll":"KKS_ExtensibleSaveFormat.dll"));
            Envelope(ext.GetType("ExtensibleSaveFormat.PluginData",true),blocks,input,outDir);
            Console.WriteLine("{0} PASS fixtures {1}/{1}, byte-identical {2}/{1} + scene envelope",host,data.Count,exact);
            return 0;
        } catch(Exception e) {
            Console.Error.WriteLine(e);return 1;
        }
    }
}
