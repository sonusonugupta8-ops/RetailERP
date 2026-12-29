using System;
using System.Linq;
using Avalonia.Controls;
using RetailERP.Services;
using static RetailERP.Models.Basket;

namespace RetailERP.Views;
public partial class MainWindow
{
    Button MenuCategoryHelp(bool options = false)
    {
        var help=B("!",()=>
        {
            var restore=PreviousDialog();
            Dialog(options?"Option examples":"Category examples",restore,null,null,
                T(options
                    ? "Enter your own choices, one per line.\nFor a category named Dishes, choices could be Rice, Dal or Breads.\nFor Meal time, choices could be Breakfast, Lunch or Dinner."
                    : "A category groups your menu items.\nYou could create Dishes, Food preference, Meal time or any name that suits your business.\nExamples are guidance only. Enter the names and choices you want."));
        });
        help.Classes.Add("field-help");
        help.Padding=new Avalonia.Thickness(0);
        help.Width=help.Height=help.MinWidth=help.MinHeight=24;
        help.FontSize=13;
        help.VerticalAlignment=Avalonia.Layout.VerticalAlignment.Center;
        ToolTip.SetTip(help,options?"See example options":"See example categories");
        return help;
    }

    void MenuCategorySettings()
    {
        Require(db.Role=="Owner","Only the owner can manage categories.");
        var list=Stack();
        if(db.MenuCategories().Count==0)list.Children.Add(T("Create your first category to group menu items."));
        foreach(var category in db.MenuCategories())
        {
            list.Children.Add(Row("*,Auto,Auto",T(category.Name,16,true),
                B("Update",()=>RenameCategory(category.Name)),
                B("Delete",()=>ConfirmChange("Delete category?",category.Name+"\nRemove this category and its selections from current menu items.",()=>
                {db.DeleteMenuCategory(category.Name);MenuCategorySettings();}))));
            foreach(string option in category.Options)
            {
                list.Children.Add(Row("*,Auto,Auto",T(option,14),
                    B("Update",()=>EditCategoryOption(category.Name,option)),
                    B("Delete",()=>ConfirmChange("Delete option?",category.Name+" • "+option+"\nRemove this option from current menu items.",()=>
                    {db.UpdateMenuOption(category.Name,option,null);MenuCategorySettings();}))));
            }
            list.Children.Add(B("+ Add option",()=>EditCategoryOption(category.Name,"")));
        }
        Dialog("Restaurant menu categories",()=>Go(6),null,null,
            Row("*,Auto",B("+ Create category",CreateMenuCategory,true),MenuCategoryHelp()),new ScrollViewer{Content=list,MaxHeight=Math.Max(180,Bounds.Height-240)});
        DialogPanel.Width=Math.Min(720,Bounds.Width-40);
    }

    void RenameCategory(string original)
    {
        var name=Box("Category name",original);
        Dialog("Update category",MenuCategorySettings,"Save",()=>
        {
            db.UpdateMenuCategory(original,V(name));MenuCategorySettings();
        },T("Category name"),name,T("Current menu assignments will use the new name."));
    }

    void EditCategoryOption(string category,string original)
    {
        var value=Box("Option name",original);
        Dialog(original==""?"Add option":"Update option",MenuCategorySettings,"Save",()=>
        {
            if(original=="")db.AddMenuOption(category,V(value));
            else db.UpdateMenuOption(category,original,V(value));
            MenuCategorySettings();
        },Row("*,Auto",T(category),MenuCategoryHelp(true)),value);
    }

    void CreateMenuCategory()
    {
        var name=Box("Category name");
        var options=Box("One option per line");
        options.AcceptsReturn=true;options.Height=110;
        Dialog("Create category",MenuCategorySettings,"Save",()=>
        {
            var categories=db.MenuCategories();
            categories.Add(new MenuCategory{Name=V(name),Options=V(options).Split(new[]{(char)13,(char)10},StringSplitOptions.RemoveEmptyEntries).Select(v=>v.Trim()).ToList()});
            db.SaveMenuCategories(categories);MenuCategorySettings();
        },Row("*,Auto",T("Category name"),MenuCategoryHelp()),name,Row("*,Auto",T("Options"),MenuCategoryHelp(true)),options);
    }
}
