using Cty.World;
using UnityEngine;
using Cty.World;


public class HandlerHandler : MonoBehaviour
{
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    [SerializeField] private CountyAttributesView attributesView;

    public void OnCountySelected(County county)
    {
        attributesView.DisplayCounty(county);
    }
    void Start()
    {
        
    }

    // Update is called once per frame
    void Update()
    {
        
    }
}
