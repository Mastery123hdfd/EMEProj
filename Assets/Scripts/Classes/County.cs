using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Newtonsoft.Json;

namespace Cty.World
{
    public class County{
        [JsonIgnore]private byte r;
        [JsonIgnore]private byte g;
        [JsonIgnore]private byte b;
        // Settable, with a parameterless constructor below. With a get-only name and only the
        // 4-argument constructor, Json.NET matches constructor parameters to the JSON key names
        // ("County", not "name"), so name can silently stay null.
        [JsonProperty("County")]
        public string name {get; set;}
        [JsonProperty("Type")]
        private string type {get; set;}


        [JsonIgnore]public int id {get; set;}

        [JsonIgnore]public Prefecture ParentPrefecture {get; set;}
        [JsonIgnore]public Province ParentProvince {get; set;}
        //LOADING PURPOSES ONLY
        [JsonProperty("District")]
        public string ParentPrefectureName {get; set;}
        [JsonProperty("Province")]
        public string ParentProvinceName {get; set;}

        [JsonIgnore] public int Population { get; set; }
        [JsonIgnore] public int Grain { get; set; }
        [JsonIgnore] public float x { get; set; }
        [JsonIgnore] public float y { get; set; }
        [JsonIgnore] public float Area { get; set; }


        public County(){}

        public County(Prefecture ParentPrefecture, Province ParentProvince, string name, int id){
            this.ParentPrefecture=ParentPrefecture;
            this.ParentProvince = ParentProvince;
            this.id = id;
            this.name = name;
            this.calcColors();
        }
        // Same layout as the id map raster: R = middle byte, G = low byte, B = high byte.
        public void calcColors(){
            this.r = (byte)((id) & 0xFF);
            this.g = (byte)((id >> 8) & 0xFF);
            this.b = (byte)((id >> 16) & 0xFF);
        }

    }
    public class Prefecture{
        public List<County> counties {get;} = new List<County>();
        public string name {get;}
        public Province ParentProvince {get;}
        public Prefecture(string name, Province Parent){
            this.name = name;
            this.ParentProvince = Parent;
        }
    }
    public class Province{
        public string name {get;}
        public List<Prefecture> prefectures {get;} = new List<Prefecture>();
        public Province(string name){
            this.name = name;
        }
    }
}
