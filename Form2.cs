using ActualizadorDoctosUnigis.Models;
using CrystalDecisions.ReportSource ;
using CrystalDecisions.CrystalReports.Engine;
 using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Forms;
 
using ActualizadorDoctosUnigis.Contoller;
 

namespace ActualizadorDoctosUnigis
{
    public partial class Form2 : Form
    {
        private TextWriter obtenerRuta;
        ObtenerRutaCompleta_Response.ObtenerRutaCompletaResponse orcr = new ObtenerRutaCompleta_Response.ObtenerRutaCompletaResponse();
        Qrys Q = new Qrys();
        DataTable DAux = new  DataTable();
        Libreria lib = new Libreria();
        string nusuario;
        string usuario;
        string estab_unigis;
        string nivel;

        // Carga de la ruta en segundo plano (ver cargar). Cada carga lleva un numero: si se abandona por tiempo
        // o se cierra la pantalla, lo que regrese despues ya no se muestra
        const string TituloMensajes = "Confirmar Ordenes";
        static readonly TimeSpan LimiteConsulta = TimeSpan.FromMinutes(15);
        int numeroCarga = 0;
        EstadoCarga cargaEnCurso;

        // Lo que esta consultando la carga en curso. Lo escribe el hilo de la carga y lo revisa el reloj de la pantalla
        // para el limite de tiempo, que aplica a las consultas a la central y a la sucursal (UNIGIS conserva sus 100 s)
        class EstadoCarga
        {
            public readonly int Numero;
            public readonly int IdRuta;
            public readonly int IdJornada;
            readonly object candado = new object();
            bool conLimite;
            string siSeVence = "";
            DateTime inicioConsulta = DateTime.UtcNow;

            public EstadoCarga(int numero, int idRuta, int idJornada)
            {
                Numero = numero;
                IdRuta = idRuta;
                IdJornada = idJornada;
            }

            public void ConsultandoCentral()
            {
                Consultando(true, "el servidor central no respondió en " + LimiteConsulta.TotalMinutes + " minutos");
            }

            public void ConsultandoSucursal(string documento)
            {
                Consultando(true, "la sucursal no respondió en " + LimiteConsulta.TotalMinutes + " minutos (documento " + documento + ")");
            }

            public void ConsultandoUnigis()
            {
                Consultando(false, "");
            }

            void Consultando(bool limite, string detalle)
            {
                lock (candado)
                {
                    conLimite = limite;
                    siSeVence = detalle;
                    inicioConsulta = DateTime.UtcNow;
                }
            }

            // Detalle para el mensaje si la consulta en curso ya paso del limite; null si no
            public string Vencida()
            {
                lock (candado)
                {
                    return conLimite && DateTime.UtcNow - inicioConsulta > LimiteConsulta ? siSeVence : null;
                }
            }
        }

        // Lo que regresa la carga, listo para mostrarse
        class RutaCargada
        {
            public ObtenerRutaCompleta_Response.ObtenerRutaCompletaResponse Ruta;
            public DataTable Direcciones;
            public DataTable Productos;
            public DataTable Motivos;
        }

        // Falla de la carga que ya trae el mensaje para el usuario; con ella la ruta no se carga
        class FallaCarga : Exception
        {
            public readonly MessageBoxIcon Icono;

            public FallaCarga(string mensaje, MessageBoxIcon icono) : base(mensaje)
            {
                Icono = icono;
            }
        }

        public Form2()
        {
            InitializeComponent();
        }

        public Form2(string n,string usuarioN,string Niv)
        {
            InitializeComponent();
            usuario = usuarioN;
            nusuario = n;
            nivel = Niv;
            this.KeyPreview = true;
            this.KeyPress += new KeyPressEventHandler(Control_KeyPress);
            this.WindowState= System.Windows.Forms.FormWindowState.Maximized;
        }
    

        private void Form2_Load(object sender, EventArgs e)
        {
            resize();
            if (nivel.Trim() == ("39") || nivel.Trim()== "1" ||   nivel.Trim() == "31")
            {
                gbx_2.Visible = true;
            }
            if (Microsoft.VisualBasic.Interaction.GetSetting("Unigis-EYP", "Formularios", "TOPF2").ToString() != "")
            {
                this.Top = Convert.ToInt32(Microsoft.VisualBasic.Interaction.GetSetting("Unigis-EYP", "Formularios", "TOPF2").ToString());
                this.Left = Convert.ToInt32(Microsoft.VisualBasic.Interaction.GetSetting("Unigis-EYP", "Formularios", "LeftF2").ToString());
                this.Width = Convert.ToInt32(Microsoft.VisualBasic.Interaction.GetSetting("Unigis-EYP", "Formularios", "WidthF2").ToString());
                this.Height = Convert.ToInt32(Microsoft.VisualBasic.Interaction.GetSetting("Unigis-EYP", "Formularios", "HeightF2").ToString());
            }


        }

        private void button1_Click(object sender, EventArgs e)
        {
            cargar();
        }
        // Consulta y muestra la ruta en el mismo hilo (solo lo usa recalcularPYC; la carga normal es cargar)
        public void refrescar(ObtenerRutaCompleta_Response.ObtenerRutaCompletaResponse orcr2)
        {
            RutaCargada cargada = new RutaCargada();
            cargada.Ruta = orcr2;
            cargada.Direcciones = Direcciones(orcr2);
            cargada.Productos = Productos(orcr2, new EstadoCarga(0, orcr2.d.IdRuta, orcr2.d.IdJornada));
            cargada.Motivos = Q.Motivos("10");
            MostrarRuta(cargada);
        }

        // Muestra la ruta ya consultada; no consulta nada
        void MostrarRuta(RutaCargada cargada)
        {
            ObtenerRutaCompleta_Response.ObtenerRutaCompletaResponse orcr2 = cargada.Ruta;
            dgv_Direcciones.DataSource = cargada.Direcciones;
            dgv_Direcciones.Columns["Direccion"].Width = 200;
            dgv_Direcciones.Columns["Cliente"].Width = 250;
            dataGridView1.DataSource = cargada.Productos;

            dataGridView1.Columns["Producto"].Width = 200;
            txt_fecha.Text = orcr2.d.FechaHoraSalida.Value.ToString("dd-MM-yyyy");
            txt_peso.Text = orcr2.d.Peso.ToString();
            txt_estado.Text = orcr2.d.Estado;
          
            //txt_estado.Text = orcr.d.CantidadOrdenes.ToString();
            if (dataGridView1.Rows.Count > 0)
               {
                    foreach (DataGridViewColumn col in dataGridView1.Columns)
                {
                    if (col.Index == 9 || col.Name == "Cantidad" || col.Name== "Motivo")
                        col.ReadOnly = false;
                    else
                        col.ReadOnly = true;
                    //Si la estableces a true la columna no será editable col.ReadOnly = true;
                    //Debes hacer exactamente lo                 contrario, establecerla a false.

                }
            }
            dataGridView1.Columns["Domicilio"].Visible = false;
            dataGridView1.Columns["Fecha"].Visible = false;
            dataGridView1.Columns["Jornada"].Visible = false;
            dataGridView1.Columns["Ruta"].Visible = false;
            dataGridView1.Columns["Nombre"].Visible = false;
            // Ya no se llama obtenerViaje: consultaba en Unigis un viaje fijo (48) y no usaba la respuesta
            ValidarMotivo(dataGridView1, cargada.Motivos);
            dataGridView1.Columns["Motivo"].Width = 200;
            dataGridView1.Sort(dataGridView1.Columns["Orden"], ListSortDirection.Ascending);

        }

        public DataTable Direcciones(ObtenerRutaCompleta_Response.ObtenerRutaCompletaResponse orc)
        {

            DataTable dt = new DataTable();

            DataColumn column;
            DataRow row;

            // Se tiene que crear primero la columna asignandole Nombre y Tipo de datos    
            column = new DataColumn();
            column.DataType = System.Type.GetType("System.String");
            column.ColumnName = "Documento";

            dt.Columns.Add(column);
            column = new DataColumn();
            column.DataType = Type.GetType("System.String");
            column.ColumnName = "Cliente";
            dt.Columns.Add(column);
            // Se tienen que crear todas las columnas que queramos
            column = new DataColumn();
            column.DataType = Type.GetType("System.String");
            column.ColumnName = "Direccion";
            dt.Columns.Add(column);

            column = new DataColumn();
            column.DataType = Type.GetType("System.String");
            column.ColumnName = "Latitud";
            dt.Columns.Add(column);

            column = new DataColumn();
            column.DataType = Type.GetType("System.String");
            column.ColumnName = "Longitud";
            dt.Columns.Add(column);
            
          


            // Se crea una fila por cada registro que necesitemos agregar    
            for (int x = 0; x < orc.d.Ordenes.Count; x++)
            {
                row = dt.NewRow();
                row["Documento"] = (orc.d.Ordenes[x].RefDocumento.ToString());
                row["Cliente"] = (orc.d.Ordenes[x].Cliente.RefCliente.ToString().TrimEnd() + "-" + orc.d.Ordenes[x].Descripcion.ToString());
                row["Direccion"] = (orc.d.Ordenes[x].Direccion.ToString());

                row["Latitud"] = (orc.d.Ordenes[x].Latitud.ToString()); ;

                row["Longitud"] = (orc.d.Ordenes[x].Longitud.ToString());
                dt.Rows.Add(row);

            }
            return dt;
        }

        // Corre en el hilo de la carga: no toca la pantalla, solo le avisa el avance. Si algo falla lanza FallaCarga
        DataTable Productos(ObtenerRutaCompleta_Response.ObtenerRutaCompletaResponse orc, EstadoCarga estado)
        {

            DataTable dt = new DataTable();
            DataTable dt2 = new DataTable();

            DataColumn column;
            DataRow row;

            // Se tiene que crear primero la columna asignandole Nombre y Tipo de datos    
            column = new DataColumn();
            column.DataType = System.Type.GetType("System.String");
            column.ColumnName = "Documento";
            dt.Columns.Add(column);
             
            // Se tienen que crear todas las columnas que queramos
            column = new DataColumn();
            column.DataType = Type.GetType("System.String");
            column.ColumnName = "Producto";
            dt.Columns.Add(column);
             

            column = new DataColumn();
            column.DataType = Type.GetType("System.String");
            column.ColumnName = "Cantidad";
            

            dt.Columns.Add(column); column = new DataColumn();
            column.DataType = Type.GetType("System.Double");
            column.ColumnName = "Peso";
            dt.Columns.Add(column);

            column = new DataColumn();
            column.DataType = Type.GetType("System.String");
            column.ColumnName = "Cliente";
            dt.Columns.Add(column);
            column = new DataColumn();
            column.DataType = Type.GetType("System.String");
            column.ColumnName = "Nombre";
            dt.Columns.Add(column);



            column = new DataColumn();
            column.DataType = Type.GetType("System.String");
            column.ColumnName = "Domicilio";
            dt.Columns.Add(column);
            column = new DataColumn();
            column.DataType = Type.GetType("System.String");
            column.ColumnName = "Fecha";
            dt.Columns.Add(column);
            column = new DataColumn();
            column.DataType = Type.GetType("System.String");
            column.ColumnName = "Jornada";
            dt.Columns.Add(column);
            column = new DataColumn();
            column.DataType = Type.GetType("System.String");
            column.ColumnName = "Ruta";
            dt.Columns.Add(column);
            column = new DataColumn();
            column.DataType = Type.GetType("System.Int16");
            column.ColumnName = "Orden";
            dt.Columns.Add(column);
            column = new DataColumn();
            column.DataType = Type.GetType("System.String");
            column.ColumnName = "Tipo_documento";
            dt.Columns.Add(column);
            column = new DataColumn();
            column.DataType = Type.GetType("System.Double");
            column.ColumnName = "IMPORTE";
            dt.Columns.Add(column);
 
            

            string tipo_documento = "";

            // Para no repetir consultas en la misma ruta: establecimiento de cada deposito y decimales de cada producto
            Dictionary<string, string> estabPorDeposito = new Dictionary<string, string>();
            Dictionary<string, int> decimalesPorProducto = new Dictionary<string, int>();

            // Se crea una fila por cada registro que necesitemos agregar
            for (int x = 0; x < orc.d.Ordenes.Count; x++)
            {
                MostrarAvance(estado, "documentos " + (x + 1) + " de " + orc.d.Ordenes.Count);
                string documento = orc.d.Ordenes[x].RefDocumento.ToString().Split('|')[0];
                string folioDoc = lib.folio(orc.d.Ordenes[x].RefDocumento.ToString(), 0);
                string tranDoc = lib.folio(orc.d.Ordenes[x].RefDocumento.ToString(), 1);

                // Tipo de pago y saldo de la factura o remision; un EdMaC (713) se busca por su movimiento interno.
                // Van como dos busquedas directas: con un OR entre facremtick y movimientos_internos SQL recorria
                // toda facremtick (de 0.1 a 1.6 s por documento en las sucursales grandes).
                // Solo se consulta cuando se usa: con TE (35) o un tipo desconocido el renglon lleva tipo "" e importe 0
                DataTable de = new DataTable();
                if (tranDoc != "35" && tranDoc != "")
                {
                    string folioSql = folioDoc.Replace("'", "''");
                    string sqlD = "select cp.nombre, f.total - f.abonos as Pendiente " +
                        " from facremtick f with (nolock) " +
                        " left join condiciones_pago cp with (nolock) on f.cond_pago = cp.condicion_pago " +
                        " where f.folio = '" + folioSql + "' and f.transaccion = '" + tranDoc + "' " +
                        " union all " +
                        " select cp.nombre, f.total - f.abonos as Pendiente " +
                        " from movimientos_internos mi with (nolock) " +
                        " inner join facremtick f with (nolock) on f.folio = mi.folio_referencia and f.transaccion = mi.transaccion_referencia " +
                        " left join condiciones_pago cp with (nolock) on f.cond_pago = cp.condicion_pago " +
                        " where mi.folio = '" + folioSql + "' and mi.transaccion = '" + tranDoc + "'";

                    string deposito = orc.d.Ordenes[x].DepositoSalida.RefDepositoExterno ?? "";
                    string estab;
                    if (!estabPorDeposito.TryGetValue(deposito, out estab))
                    {
                        estado.ConsultandoCentral();
                        estab = DelServidorCentral(() => obtener_estab(deposito));
                        if (estab == null)
                            throw new FallaCarga("El depósito " + deposito.Trim() + " no tiene configurada una sucursal. Avise a Sistemas.", MessageBoxIcon.Warning);
                        estabPorDeposito[deposito] = estab;
                    }

                    estado.ConsultandoSucursal(documento);
                    try
                    {
                        de = Q.Consultar(sqlD, estab);
                    }
                    catch (Exception ex)
                    {
                        throw new FallaCarga("No se pudo consultar la información de los documentos en la sucursal. Revise la conexión a la red e intente de nuevo." +
                            Detalle("documento " + documento + " – " + Libreria.MensajeError(ex)), MessageBoxIcon.Error);
                    }
                    if (de.Rows.Count == 0)
                        throw new FallaCarga("No se encontró el documento " + documento + " en la sucursal.", MessageBoxIcon.Warning);
                }



                // Un documento que llega de Unigis sin renglones se salta (antes tronaba aunque el codigo ya lo intentaba)
                int contadoritems = orc.d.Ordenes[x].Items == null ? 0 : orc.d.Ordenes[x].Items.Count;
                for (int y = 0; y < contadoritems; y++)
                {
                    string producto = orc.d.Ordenes[x].Items[y].RefDocumento.ToString().TrimEnd();
                    int nDecimales;
                    if (!decimalesPorProducto.TryGetValue(producto, out nDecimales))
                    {
                        estado.ConsultandoCentral();
                        int? encontrado = DelServidorCentral(() => lib.NumeroDecimales(producto));
                        if (encontrado == null)
                            throw new FallaCarga("El producto " + producto + " (documento " + documento + ") no existe en el catálogo de productos.", MessageBoxIcon.Warning);
                        nDecimales = encontrado.Value;
                        decimalesPorProducto[producto] = nDecimales;
                    }

                    row = dt.NewRow();
                    row["Documento"] = (orc.d.Ordenes[x].RefDocumento.ToString());

                    row["Producto"] = (orc.d.Ordenes[x].Items[y].RefDocumento.ToString().TrimEnd() + "-" + orc.d.Ordenes[x].Items[y].Descripcion.ToString());

                    if (orc.d.Ordenes[x].Items[y].Cantidad.ToString() != "0")
                    {
                        row["Cantidad"] = lib.Decimales(orc.d.Ordenes[x].Items[y].Cantidad.ToString(), nDecimales);
                    }
                    else
                    {
                        row["Cantidad"] = lib.Decimales(orc.d.Ordenes[x].Items[y].Bulto.ToString(), nDecimales);
                    }

                    row["Peso"] = Convert.ToDouble( orc.d.Ordenes[x].Items[y].Peso.ToString());
                
                    row["Cliente"] = (orc.d.Ordenes[x].Cliente.RefCliente.ToString().TrimEnd() + "-" + orc.d.Ordenes[x].Descripcion.ToString());
                    row["Domicilio"] = (orc.d.Ordenes[x].Direccion.ToString());
                    row["Fecha"] = orc.d.FechaHoraSalida.Value.ToString("dd-MM-yyyy");
                    row["Jornada"] = orc.d.IdJornada.ToString();
                    row["Ruta"] = orc.d.IdRuta.ToString();
                    row["Nombre"] = usuario;
                    row["Orden"] = (orc.d.Ordenes[x].Orden);

                    //MessageBox.Show(lib.folio(orc.d.Ordenes[x].RefDocumento.ToString(), 1));
                    if (lib.folio(orc.d.Ordenes[x].RefDocumento.ToString(), 1) == "35" || lib.folio(orc.d.Ordenes[x].RefDocumento.ToString(), 1) == "" )
                    {
                        row["Tipo_documento"] = "";
                        row["Importe"] = 0;
                    }
                    else
                    {
                            row["Tipo_documento"] = de.Rows[0].ItemArray[0].ToString();
                        row["Importe"] = Convert.ToDouble(de.Rows[0].ItemArray[1].ToString());
                    }
                    dt.Rows.Add(row);
                }

            }


            dt.DefaultView.Sort = "Orden";
            dt = dt.DefaultView.ToTable(true);

            return dt;  
        }

        private void dataGridView1_CellMouseClick(object sender, DataGridViewCellMouseEventArgs e)
        {
            btn_imp.Enabled = true;
        }

        private void dataGridView1_CellLeave(object sender, DataGridViewCellEventArgs e)
        {

        }

        private void dataGridView1_Leave(object sender, EventArgs e)
        {

        }

        private void button2_Click(object sender, EventArgs e )
        {
            //MessageBox.Show(Directory.GetCurrentDirectory() + "/R1534-UNIGIS.rpt");
             ReportDocument rp = new  ReportDocument();
            //MessageBox.Show(Directory.GetCurrentDirectory() + "/R1534.rpt") ;
            rp.Load(Directory.GetCurrentDirectory()+ "/R1534-Unigis-Preruta.rpt");
            StringBuilder qry = new StringBuilder();
            DataColumn column = new DataColumn();


            if (ContainColumn("Producto", DAux))
            { DAux.Columns["Producto"].ColumnName = "Cod_Prod";}
            if (ContainColumn("Documento", DAux)) { DAux.Columns["Documento"].ColumnName = "Folio"; }
            if (ContainColumn("Jornada", DAux)) { DAux.Columns["Jornada"].ColumnName = "notas"; }
            if (ContainColumn("ruta", DAux)) { DAux.Columns["ruta"].ColumnName = "notasEmbarque"; }
            rp.SetDataSource(DAux);
            Impresion imp = new Impresion(rp);
            imp.Show();




        }

        public void eliminarProd(ObtenerRutaCompleta_Response.ObtenerRutaCompletaResponse orc, string Doc, string prod)
        {
            ////eliminar seleccionado 
            ////int cont = orc.d.Ordenes.Count;
            ////for (int x = 0; x < cont; x++)
            ////{
            ////    int cont2 = orc.d.Ordenes[x].Items.Count;   
            ////    for (int y = 0; y < cont2; y++)
            ////    {
                  
            ////        if (orc.d.Ordenes[x].RefDocumento.ToString() == Doc && orc.d.Ordenes[x].Items[y].RefDocumento.ToString().TrimEnd() == prod)
            ////        {
            ////            orc.d.Ordenes[x].Items.RemoveAt(y);

            ////            if (orc.d.Ordenes[x].Items.Count == 0)
            ////                {
            ////                orc.d.Ordenes.RemoveAt(x);
                            
            ////                }
            ////        }
            ////    }
            //}

            //dataGridView1.DataSource = Productos(orcr);
            //recalcularPYC(orcr);
        }
        public void recalcularPYC(ObtenerRutaCompleta_Response.ObtenerRutaCompletaResponse orc)
        {
            //orc.d.Ordenes[].Peso
            //orc.d.Ordenes[].Bulto
            //    orc.d.Peso
            //    orc.d.Bultos
            decimal pesototal=0;
            int bultosT = 0;
            for (int x = 0; x < orc.d.Ordenes.Count; x++)
            {
                decimal peso= 0;
                int bultos=0;
                for (int y = 0; y < orc.d.Ordenes[x].Items.Count; y++)
                {
                    peso = peso + Convert.ToDecimal(orc.d.Ordenes[x].Items[y].Peso);
                    bultos= bultos+ Convert.ToInt16(orc.d.Ordenes[x].Items[y].Bulto);
                }
                orc.d.Ordenes[x].Peso = peso;
                orc.d.Ordenes[x].Bulto = bultos;
                orc.d.CantidadOrdenes = orc.d.Ordenes.Count;
                pesototal = pesototal + peso;
                bultosT = bultosT + bultos;
            }
            orc.d.Peso = pesototal;
            orc.d.Bultos = bultosT;
            refrescar(orc);
         
           

        }

        private void btn_Editar_Click(object sender, EventArgs e)
        {
            int flag = 0;
            for (int i = 0; i < orcr.d.Ordenes.Count; i++)
            {
                if ( orcr.d.Ordenes[i].Estado.ToUpper() == "ENTREGADO" || orcr.d.Ordenes[i].Estado.ToUpper() == "NO ENTREGADO" || orcr.d.Ordenes[i].Estado.ToUpper() == "ENTREGA PARCIAL")
                {
                    flag = flag + 1;
                }
            }

            if (flag == 0)
            {
                dataGridView1.Enabled = true;
                dgv_Direcciones.Enabled = true;
                btn_guardar.Enabled = true;
                btn_Editar.Enabled = false; }
            else { MessageBox.Show("No se puede editar Ordenes con estatus PLANIFICADO||ENTREGADO||NO ENTREGADO||ENTREGA PARCIAL "); }
        }

        private void btn_guardar_Click(object sender, EventArgs e)
        {
            btn_Editar.Enabled = true;
            btn_guardar.Enabled = false;

        
            GuardarModificacion(dataGridView1, orcr);

        }

        public void GuardarModificacion(DataGridView dgv , ObtenerRutaCompleta_Response.ObtenerRutaCompletaResponse orc)
        {
            string[] prod;
                
                for (int x = 0; x < orc.d.Ordenes.Count; x++)
            {
                decimal peso = 0;
                int bultos = 0;
                for (int y = 0; y < orc.d.Ordenes[x].Items.Count; y++)
                {
                    foreach (DataGridViewRow item in dataGridView1.Rows)
                    {

                        prod = item.Cells["Producto"].Value.ToString().Split('-');
                     
                        if (prod[0].ToString() == orc.d.Ordenes[x].Items[y].RefDocumento.ToString() && item.Cells["Documento"].Value.ToString()==orc.d.Ordenes[x].RefDocumento.ToString() )
                        {
                            double pu = orc.d.Ordenes[x].Items[y].Peso / orc.d.Ordenes[x].Items[y].Bulto;
                            if (Double.IsNaN(pu))
                            {
                                pu = 0;
                            }
                            orc.d.Ordenes[x].Items[y].Bulto = Convert.ToDouble(item.Cells["Cantidad"].Value.ToString());
                            // orc.d.Ordenes[x].Items[y].Bulto = Convert.ToInt32(item.Cells[2].Value.ToString());
                            orc.d.Ordenes[x].Items[y].Cantidad = Convert.ToDouble(item.Cells["Cantidad"].Value.ToString());
                            orc.d.Ordenes[x].Items[y].Peso = Convert.ToDouble(item.Cells["Cantidad"].Value.ToString()) * pu;
                            // MessageBox.Show((Convert.ToDouble(item.Cells["Cantidad"].Value.ToString()) * pu).ToString());
                            orc.d.Ordenes[x].Items[y].IdOrdenItem.ToString();
                        }
                     }
                }
                    
            }
             
            orcr = orc;
            //recalcularPYC(orc);
            xmlwriterOrden xmlw = new xmlwriterOrden();
            DataTable dtGX = dataGridView1.DataSource as DataTable;
            dtGX.DefaultView.Sort = "ORDEN";
            dtGX = dtGX.DefaultView.ToTable();

            DAux.DefaultView.Sort = "ORDEN";
            DAux = DAux.DefaultView.ToTable();

            for (int x = 0; x < orcr.d.Ordenes.Count; x++)
            {
                if (orcr.d.Ordenes[x].Estado == "Inicial")
                {
                    xmlw.stringtoxmlMOrden_INICIAL(orcr.d.Ordenes[x]);
                }

            }




            if (ValidarCantidades(DAux, dtGX))
            {
                List<string> xmls = xmlw.stringtoxmlMOrden(orcr);

                




                try
                {
                    for (int i = 0; i < xmls.Count; i++)
                    {
                        using (var client = new HttpClient())
                        {
                            System.Net.ServicePointManager.SecurityProtocol = System.Net.SecurityProtocolType.Ssl3;
                            System.Net.ServicePointManager.SecurityProtocol = System.Net.SecurityProtocolType.Tls12;
                            var endpoint = new Uri("https://grupo-eyp.unigis.com/mapi/soap/logistic/service.asmx?op=ModificarEstadoOrdenEntrega");
                            //var result = client.GetAsync(endpoint).Result;
                            //var xmlR = result.Content.ReadAsStringAsync().Result;


                            var paylod = new StringContent(xmls[i], Encoding.UTF8, "text/xml");
                             var result = client.PostAsync(endpoint, paylod).Result.Content.ReadAsStringAsync().Result;



                            btn_Editar.Enabled = true;
                            btn_guardar.Enabled = false;
                         }
                    }

                    DAux = dataGridView1.DataSource as DataTable;
                    DAux.DefaultView.Sort = "Orden";
                    DAux = DAux.DefaultView.ToTable();

               



                    MessageBox.Show("Actualizacion Correcta");
                    Q.ActualizarRuta( txt_Jornada.Text, txt_Ruta.Text, nusuario);
                    CrystalDecisions.CrystalReports.Engine.ReportDocument rp =  new CrystalDecisions.CrystalReports.Engine.ReportDocument();
                    rp.Load(Directory.GetCurrentDirectory() + "/R1534-UNIGIS.rpt");
                    StringBuilder qry = new StringBuilder();
                    DataColumn column = new DataColumn();

                    if (ContainColumn("Producto", DAux))
                    { DAux.Columns["Producto"].ColumnName = "Cod_Prod"; }
                    if (ContainColumn("Documento", DAux)) { DAux.Columns["Documento"].ColumnName = "Folio"; }
                    if (ContainColumn("Jornada", DAux)) { DAux.Columns["Jornada"].ColumnName = "notas"; }
                    if (ContainColumn("ruta", DAux)) { DAux.Columns["ruta"].ColumnName = "notasEmbarque"; }
                    rp.SetDataSource(DAux);
                    Impresion imp = new Impresion(rp);
                    imp.Show();
                    limpiar();
                    
                }


                catch (Exception e)
                {
                    MessageBox.Show("Actualización Incorrecta  Error: " + e.Message);
                }
            }

            }

        private void txt_Jornada_KeyPress(object sender, KeyPressEventArgs e)
        {
            if (!char.IsControl(e.KeyChar) && !char.IsDigit(e.KeyChar)  )
            {
                e.Handled = true;
            }
        }

        private void txt_Ruta_KeyPress(object sender, KeyPressEventArgs e)
        {
            if (!char.IsControl(e.KeyChar) && !char.IsDigit(e.KeyChar)  )
            {
                
                e.Handled = true;
            }
        }

        private void txt_Ruta_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode.ToString() == "F2")
            {
               // GridBusqueda gb = new GridBusqueda(txt_Jornada, nusuario, txt_Ruta);
                GridBusqueda gb = new GridBusqueda(txt_Jornada, nusuario, txt_Ruta);
                gb.Show();
           
            }
            if (e.KeyCode == Keys.Enter){

                cargar();   // cargar valida IdRuta e IdJornada
            }
        }

        private void txt_Jornada_KeyDown(object sender, KeyEventArgs e)
        {

        }

        private void CrearEmbarque(ObtenerRutaCompleta_Response.ObtenerRutaCompletaResponse orcr)
        {

            MessageBox.Show(orcr.d.FechaHoraSalida.ToString());
            MessageBox.Show(orcr.d.FechaHoraSalida.ToString());
             

        }
        public void obtenerViaje(int idviaje)
        {
            ObtenerViajeID orc = new ObtenerViajeID();
            orc.ApiKey = 1234;
            orc.IdViaje = 48;



            string jsonString = JsonConvert.SerializeObject(orc);
            ObtenerViaje_Response.Rootobject OVR = new ObtenerViaje_Response.Rootobject();
            //MessageBox.Show(xml.stringtoxml(aux));
            //  string msj = xml.stringtoxml(aux).ToString();
            using (var client = new HttpClient())
            {
            
                System.Net.ServicePointManager.SecurityProtocol = System.Net.SecurityProtocolType.Tls12;

                var endpoint = new Uri("https://grupo-eyp.unigis.com/mapi/soap/logistic/service.asmx/ConsultarViaje");
                //var result = client.GetAsync(endpoint).Result;
                //var xmlR = result.Content.ReadAsStringAsync().Result;

                var paylod = new StringContent(jsonString, Encoding.UTF8, "application/json");
                var result = client.PostAsync(endpoint, paylod).Result.Content.ReadAsStringAsync().Result;
                // MessageBox.Show(result);
                OVR = JsonConvert.DeserializeObject<ObtenerViaje_Response.Rootobject>(result);
                //orcr = JsonConvert.DeserializeObject<ObtenerRutaCompleta_Response.ObtenerRutaCompletaResponse>(result);




            }
         
        }

        // motivos: razones de no surtido (Q.Motivos), ya consultadas por la carga
        public void ValidarMotivo(DataGridView dgv, DataTable motivos)
        {
            bool Flag = true;
            foreach(DataGridViewColumn column in dataGridView1.Columns)
            {
                if (column.Name == "Motivo")
                {
                    Flag = false;
                }
            }
            

            if (Flag)
            {
                DataGridViewComboBoxColumn dcom = new DataGridViewComboBoxColumn();
               // dcom.HeaderText = "Motivo";
                dcom.Name = "Motivo";
                dcom.Items.Add("");
                foreach (DataRow row in motivos.Rows)
                {
                    dcom.Items.Add(row[0]);
                }
                dgv.Columns.Add(dcom);
            }
            else { 
                return; }

        }
        private bool ContainColumn(string columnName, DataTable table)
        {
            DataColumnCollection columns = table.Columns;
            if (columns.Contains(columnName))
            {
                return true;
            }
            return false;
        }

    

        public void resize( )
        { 
            panel1.Width = this.Width;
            panel1.Height = this.Height;
            dataGridView1.Width = Convert.ToInt16(this.Width * 0.62144);
            dgv_Direcciones.Width = Convert.ToInt32(this.Width * 0.7956);
            txt_Jornada.Width = Convert.ToInt32(this.Width * 0.09165);
            txt_fecha.Width = Convert.ToInt32(this.Width * 0.09165);
            txt_estado.Width = Convert.ToInt32(this.Width * 0.09165);
            txt_Ruta.Width = Convert.ToInt32(this.Width * 0.09165);
            double pad = 0.02474 * this.Width;
            label2.Location = new System.Drawing.Point(Convert.ToInt32(pad) + txt_Jornada.Location.X + txt_Jornada.Width, label2.Location.Y);
            pad = 0.01283 * this.Width;
            txt_fecha.Location = new System.Drawing.Point(Convert.ToInt32(pad) + label2.Location.X + label2.Width, txt_fecha.Location.Y);
            pad = 0.02474 * this.Width;
            label5.Location = new System.Drawing.Point(Convert.ToInt32(pad) + txt_Jornada.Location.X + txt_Jornada.Width, label5.Location.Y);
            pad = 0.01283 * this.Width;
            txt_estado.Location = new System.Drawing.Point(Convert.ToInt32(pad) + label5.Location.X + label5.Width, txt_estado.Location.Y);
            //Incrementar Height
            dataGridView1.Height = Convert.ToInt16(this.Height * 0.315181);
            dgv_Direcciones.Height = Convert.ToInt16(this.Height * 0.26897);
            label3.Location = new System.Drawing.Point(label3.Location.X, dataGridView1.Height + dataGridView1.Location.Y + 20);
            dgv_Direcciones.Location = new System.Drawing.Point(dgv_Direcciones.Location.X, label3.Height + label3.Location.Y + 10);
        }
        private void Form2_ResizeEnd(object sender, EventArgs e)
        {
            resize();
        }

        private void Form2_SizeChanged(object sender, EventArgs e)
        {
            resize();
        }

        private void txt_Ruta_TextChanged(object sender, EventArgs e)
        {
            QuitarEspaciosOrillas(txt_Ruta);
        }

        // Lo que se pega en IdRuta o IdJornada se queda tal cual, solo sin espacios al inicio ni al final
        // (al teclear no entran espacios: solo se aceptan digitos). cargar valida que sea un numero
        static void QuitarEspaciosOrillas(TextBox caja)
        {
            string texto = caja.Text;
            string limpio = texto.Trim();
            if (limpio == texto)
                return;

            int cursor = caja.SelectionStart - (texto.Length - texto.TrimStart().Length);
            caja.Text = limpio;
            caja.SelectionStart = Math.Max(0, Math.Min(cursor, limpio.Length));
        }


        public bool ValidarCantidades(DataTable DA, DataTable DG)
        {
            string msg = "";
            List<string> insert= new List<string>();
            //MessageBox.Show( dataGridView1.Rows[0].Cells[9].Value.ToString()); 
            for (int x = 0; x < DA.Rows.Count; x++)
            {
                if (DA.Rows[x]["Cantidad"].ToString() != DG.Rows[x]["Cantidad"].ToString())
                {

                    if (Convert.ToDouble(DG.Rows[x]["Cantidad"].ToString()) < Convert.ToDouble(DA.Rows[x]["Cantidad"].ToString()))
                    {
                        if(dataGridView1.Rows[x].Cells["Motivo"].Value  ==null)
                        msg = msg + ("Cantidades Diferentes del producto " + DG.Rows[x][1].ToString() + " Cantidad Programada : " + DA.Rows[x]["Cantidad"].ToString() + " Cantidad Modificada : " + DG.Rows[x]["Cantidad"].ToString()+Environment.NewLine + "Favor de Seleccionar Motivo"+ Environment.NewLine+ Environment.NewLine);

                        if (dataGridView1.Rows[x].Cells["Motivo"].Value != null)
                        {
                            //MessageBox.Show(dataGridView1.Rows[x].Cells["Motivo"].Value.ToString(),usuario);
                            //  dataGridView1.Rows[x].Cells["Motivo"]  ;
                            string motivo=dataGridView1.Rows[x].Cells["Motivo"].Value.ToString().Substring(0, dataGridView1.Rows[x].Cells["Motivo"].Value.ToString().IndexOf('|'));
                            //MessageBox.Show(lib.folio(dataGridView1.Rows[x].Cells["Documento"].Value.ToString(),0));
                            //MessageBox.Show(lib.folio(dataGridView1.Rows[x].Cells["Documento"].Value.ToString(),1));
                            //MessageBox.Show( dataGridView1.Rows[x].Cells["Ruta"].Value.ToString() );
                            //MessageBox.Show(dataGridView1.Rows[x].Cells["Jornada"].Value.ToString());
                            //MessageBox.Show(Convert.ToDouble(DG.Rows[x]["Cantidad"].ToString()) + "  " + Convert.ToDouble(DA.Rows[x]["Cantidad"].ToString()));
                            // MessageBox.Show(Convert.ToDouble(DG.Rows[x]["Peso"].ToString()) + "  " + Convert.ToDouble(DA.Rows[x]["Peso"].ToString()));
                            //MessageBox.Show(dataGridView1.Rows[x].Cells["Producto"].Value.ToString().Substring(0, dataGridView1.Rows[x].Cells["Producto"].Value.ToString().IndexOf('-')));
                            

                            string sql = "Insert into Historico_unigis (Movimiento  ,Documento  ,Transaccion ,Cod_prod ,cantidad_anterior ,Cantidad , peso_anterior ,Peso ,Cliente ,Razon, usuario ,fecha )" +
                                        "Values ('ORDEN','" + lib.folio(dataGridView1.Rows[x].Cells["Documento"].Value.ToString(), 0) + "','" + lib.folio(dataGridView1.Rows[x].Cells["Documento"].Value.ToString(), 1) + "','"+ dataGridView1.Rows[x].Cells["Producto"].Value.ToString().Substring(0, dataGridView1.Rows[x].Cells["Producto"].Value.ToString().IndexOf('-')) + "'," +
                                        ""+  DA.Rows[x]["Cantidad"].ToString() + " , "+ DG.Rows[x]["Cantidad"].ToString() + ","+ DA.Rows[x]["Peso"].ToString() + ","+  DG.Rows[x]["Peso"].ToString() + ",'"+ dataGridView1.Rows[x].Cells["Cliente"].Value.ToString().Substring(0, dataGridView1.Rows[x].Cells["Cliente"].Value.ToString().IndexOf('-')) + "'," +
                                        "'"+motivo+"','500','"+DateTime.Now.ToString("yyy-MM-dd HH:mm:ss")+"')";
                            insert.Add(sql);
                        }
                    }
                    if (Convert.ToDouble(DG.Rows[x]["Cantidad"].ToString()) > Convert.ToDouble(DA.Rows[x]["Cantidad"].ToString())) {
                        msg = msg + ("Documento con Cantidades mayores a las programdas " + DG.Rows[x][1].ToString() +" Cantidad Programada : "+ DA.Rows[x]["Cantidad"].ToString() +" Cantidad Modificada : "+ DG.Rows[x]["Cantidad"].ToString() + Environment.NewLine);
                    }

                }
            }
            if (msg == "")
            {

             

                foreach(string s in insert)
                {
                    Q.Consultar(s, estab_unigis);
                }

                return true;

            }
            else {
                MessageBox.Show(msg);
                return false;
            
                }
        }

        private void dataGridView1_CellValueChanged(object sender, DataGridViewCellEventArgs e)
        {
            if (dataGridView1.Columns[e.ColumnIndex].Name == "Motivo")
            {
                return;
            }

            //Try convertir datos a numeros 
            DAux.DefaultView.Sort = "Orden";
            DAux = DAux.DefaultView.ToTable(true);
            try { 
            
                if(dataGridView1.CurrentRow.Cells["Cantidad"].Value!=null)
                Convert.ToDouble(dataGridView1.CurrentRow.Cells["Cantidad"].Value.ToString());
            }
            catch
            {
                dataGridView1.CurrentRow.Cells["Cantidad"].Value = "1";
                return;
            }
            string p=dataGridView1.CurrentRow.Cells["Producto"].Value.ToString().Substring(0, dataGridView1.CurrentRow.Cells["Producto"].Value.ToString().IndexOf('-'));
            double pu = Convert.ToDouble(DAux.Rows[e.RowIndex]["Peso"].ToString()) / Convert.ToDouble(DAux.Rows[e.RowIndex]["Cantidad"].ToString());
            string cantidad =   lib.Decimales(dataGridView1.CurrentRow.Cells["Cantidad"].Value.ToString(),p) ;
            
            
            DataTable dg = dataGridView1.DataSource as DataTable;
           
            for (int x = 0; x < DAux.Rows.Count; x++)
            {
                if (DAux.Rows[x]["Cantidad"].ToString() != dg.Rows[x]["Cantidad"].ToString().ToString())
                {


                    if (Convert.ToDouble(dg.Rows[x]["Cantidad"].ToString()) > Convert.ToDouble(DAux.Rows[x]["Cantidad"].ToString()))
                    {
                        cantidad = DAux.Rows[x]["Cantidad"].ToString();
                        break;
                    }
                }

                }

             


                DataTable dt = new DataTable();
            
            dt = dg;
            dt.DefaultView.Sort="Orden";
            dt = dt.DefaultView.ToTable(true);
            string puString = (Convert.ToDouble(cantidad) * pu).ToString();
            dt.Rows[e.RowIndex]["Cantidad"] = cantidad;
            dt.Rows[e.RowIndex]["Peso"] = puString;
            dataGridView1.DataSource = dt;
            //dataGridView1.CurrentRow.Cells["Cantidad"].Value = cantidad;
            // dataGridView1.CurrentRow.Cells["Peso"].Value =  puString;
        }

        private void dgv_Direcciones_KeyPress(object sender, KeyPressEventArgs e)
        {
           
        }
        private void Control_KeyPress(object sender, KeyPressEventArgs e)
        {
            
            
            if (dataGridView1.Rows.Count >0) 
            {
                int columnIndex = dataGridView1.CurrentCell.ColumnIndex;
                string columnName = dataGridView1.Columns[columnIndex].Name;
                if (columnName== "Cantidad")
                {
                    if (!Char.IsDigit(e.KeyChar) &&
                 e.KeyChar != (char)Keys.Back &&
                 e.KeyChar != '.')
                    {
                        e.Handled = true;
                    }
                    else
                    {
                        if (e.KeyChar == '.')
                        { 
                            if (ActiveControl.Text.ToString().Contains('.'))//Text.Contains('.'))
                                e.Handled = true;
                            else
                                e.Handled = false;
                        }
                    }
                } 
            }
        }

    private void controlKeypress(object sender, KeyPressEventArgs e)
        {
            
        }
    public void limpiar()
        {
            
            txt_Jornada.Text = "";
            txt_Ruta.Text = "";
            txt_peso.Text = "";
            txt_fecha.Text = "";
            txt_estado.Text = "";
          //  btn_Editar.Enabled = false;
          //  btn_guardar.Enabled = false;
            dgv_Direcciones.Columns.Clear();
            dataGridView1.Columns.Clear();
            dataGridView1.Refresh();
            dgv_Direcciones.RefreshEdit();
        }

        // Carga la ruta en segundo plano: la pantalla no se congela y muestra el avance. Mientras carga quedan
        // bloqueados la captura, Editar, Guardar e imprimir. Si algo falla, la ruta no se carga y se avisa por que
        public void cargar()
        {
            string ruta = txt_Ruta.Text.Trim();
            string jornada = txt_Jornada.Text.Trim();
            int idRuta;
            int idJornada;

            if (ruta == "")
            {
                AvisoCaptura("Debes ingresar un IdRuta.", txt_Ruta);
                return;
            }
            if (!int.TryParse(ruta, NumberStyles.None, CultureInfo.InvariantCulture, out idRuta))
            {
                AvisoCaptura("El IdRuta no es válido.", txt_Ruta);
                return;
            }
            if (jornada == "")
            {
                AvisoCaptura("Debes ingresar un IdJornada.", txt_Jornada);
                return;
            }
            if (!int.TryParse(jornada, NumberStyles.None, CultureInfo.InvariantCulture, out idJornada))
            {
                AvisoCaptura("El IdJornada no es válido.", txt_Jornada);
                return;
            }

            EstadoCarga estado = new EstadoCarga(++numeroCarga, idRuta, idJornada);
            IniciarCarga(estado);
            Libreria.EnSegundoPlano(this, () => ConsultarRuta(estado), (cargada, error) => TerminarCarga(estado, cargada, error));
        }

        void AvisoCaptura(string mensaje, TextBox campo)
        {
            MessageBox.Show(mensaje, TituloMensajes, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            campo.Focus();
        }

        // Todo lo que consulta la carga. Corre en otro hilo: no toca la pantalla, solo le avisa el avance
        RutaCargada ConsultarRuta(EstadoCarga estado)
        {
            string ruta = estado.IdRuta.ToString(CultureInfo.InvariantCulture);
            string jornada = estado.IdJornada.ToString(CultureInfo.InvariantCulture);

            // La ruta debe estar registrada en la central y el usuario debe tener asignado su deposito
            MostrarAvance(estado, "revisando la ruta");
            estado.ConsultandoCentral();
            string deposito = DelServidorCentral(() =>
            {
                DataTable auth = Q.Consultar("select distinct Operacion from EYP_Unis_ruta where IdRuta='" + ruta + "' and IdJornada='" + jornada + "'");
                return auth.Rows.Count == 0 ? null : auth.Rows[0].ItemArray[0].ToString();
            });
            if (deposito == null)
                throw new FallaCarga("No existe la ruta " + ruta + " en la jornada " + jornada + ". Revise que IdRuta e IdJornada estén bien escritos.", MessageBoxIcon.Warning);
            if (!DelServidorCentral(() => EstabUser(nusuario, deposito)))
                throw new FallaCarga("No tiene permisos para realizar movimientos en el depósito " + deposito.Trim() + ".", MessageBoxIcon.Warning);

            MostrarAvance(estado, "consultando UNIGIS");
            estado.ConsultandoUnigis();
            ObtenerRutaCompleta_Response.ObtenerRutaCompletaResponse respuesta;
            try
            {
                respuesta = ObtenerRutaCompleta(estado.IdJornada, estado.IdRuta);
            }
            catch (Exception ex)
            {
                throw new FallaCarga("No se pudo consultar la ruta en UNIGIS. Revise la conexión a internet e intente de nuevo." + Detalle(Libreria.MensajeError(ex)), MessageBoxIcon.Error);
            }
            if (respuesta == null || respuesta.d == null)
                throw new FallaCarga("La ruta " + ruta + " en la jornada " + jornada + " no existe en UNIGIS.", MessageBoxIcon.Warning);

            RutaCargada cargada = new RutaCargada();
            cargada.Ruta = respuesta;
            cargada.Direcciones = Direcciones(respuesta);
            cargada.Productos = Productos(respuesta, estado);
            estado.ConsultandoCentral();
            cargada.Motivos = DelServidorCentral(() => Q.Motivos("10"));
            return cargada;
        }

        // ObtenerRutaCompleta de Unigis, igual que antes (un HttpClient nuevo, que espera hasta 100 s).
        // Si la ruta no existe Unigis responde 200 con "d" en null; cualquier otra respuesta es una falla de Unigis
        ObtenerRutaCompleta_Response.ObtenerRutaCompletaResponse ObtenerRutaCompleta(int idJornada, int idRuta)
        {
            ObtenerRutaCompleta_clase orc = new ObtenerRutaCompleta_clase();
            orc.ApiKey = 1234;
            orc.IdJornada = idJornada;
            orc.IdRuta = idRuta;
            string jsonString = JsonConvert.SerializeObject(orc);

            using (var client = new HttpClient())
            {
                System.Net.ServicePointManager.SecurityProtocol = System.Net.SecurityProtocolType.Ssl3;
                System.Net.ServicePointManager.SecurityProtocol = System.Net.SecurityProtocolType.Tls12;

                var endpoint = new Uri("https://grupo-eyp.unigis.com/mapi/soap/logistic/service.asmx/ObtenerRutaCompleta");
                var paylod = new StringContent(jsonString, Encoding.UTF8, "application/json");
                HttpResponseMessage respuesta = client.PostAsync(endpoint, paylod).Result;
                string result = respuesta.Content.ReadAsStringAsync().Result;
                if (!respuesta.IsSuccessStatusCode)
                    throw new HttpRequestException("UNIGIS respondió " + (int)respuesta.StatusCode + " " + respuesta.ReasonPhrase);
                return JsonConvert.DeserializeObject<ObtenerRutaCompleta_Response.ObtenerRutaCompletaResponse>(result);
            }
        }

        // Consulta a la central dentro de la carga: si falla, el mensaje es el de la central
        static T DelServidorCentral<T>(Func<T> consulta)
        {
            try
            {
                return consulta();
            }
            catch (Exception ex)
            {
                throw new FallaCarga("No se pudo conectar con el servidor central. Revise la conexión a la red e intente de nuevo." + Detalle(Libreria.MensajeError(ex)), MessageBoxIcon.Error);
            }
        }

        static string Detalle(string detalle)
        {
            return Environment.NewLine + Environment.NewLine + "Detalle: " + detalle;
        }

        // Lo llama el hilo de la carga; el texto se pone en la pantalla solo si esa carga sigue en curso
        void MostrarAvance(EstadoCarga estado, string avance)
        {
            try
            {
                BeginInvoke(new Action(() =>
                {
                    if (estado.Numero == numeroCarga && cargaEnCurso != null)
                        lbl_Cargando.Text = "Cargando ruta " + estado.IdRuta + "… " + avance;
                }));
            }
            catch (InvalidOperationException) { }   // la pantalla se cerro mientras se consultaba
        }

        void IniciarCarga(EstadoCarga estado)
        {
            cargaEnCurso = estado;
            LimpiarResultados();
            HabilitarCaptura(false);
            btn_Editar.Enabled = false;
            btn_guardar.Enabled = false;
            btn_imp.Enabled = false;
            lbl_Cargando.Text = "Cargando ruta " + estado.IdRuta + "…";
            lbl_Cargando.Visible = true;
            pb_Cargando.Visible = true;
            UseWaitCursor = true;
            tmr_Carga.Start();
        }

        void TerminarCarga(EstadoCarga estado, RutaCargada cargada, Exception error)
        {
            if (IsDisposed || estado.Numero != numeroCarga || cargaEnCurso == null)
                return;   // se abandono por tiempo: ya se aviso al usuario
            DetenerCarga();

            if (error != null)
            {
                MostrarFalla(estado, error);
                return;
            }

            try
            {
                orcr = cargada.Ruta;
                MostrarRuta(cargada);
                // Copia con las cantidades programadas, sacada de la tabla que se acaba de armar
                // (antes se volvia a llamar Productos y se repetian todas sus consultas)
                DAux = (dataGridView1.DataSource as DataTable).Copy();
                estab_unigis = orcr.d.DepositoSalida.RefDepositoExterno.ToString();
            }
            catch (Exception ex)
            {
                LimpiarResultados();
                MostrarFalla(estado, ex);
                return;
            }

            btn_Editar.Enabled = true;
            btn_guardar.Enabled = false;
            btn_imp.Enabled = true;
            if (orcr.d.Estado != "Confirmada")
                MessageBox.Show("Solo se pueden modificar rutas con estatus «Confirmada».", TituloMensajes, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        void MostrarFalla(EstadoCarga estado, Exception error)
        {
            FallaCarga falla = error as FallaCarga;
            if (falla != null)
                MessageBox.Show(falla.Message, TituloMensajes, MessageBoxButtons.OK, falla.Icono);
            else
                MessageBox.Show("No se pudo cargar la ruta " + estado.IdRuta + " de la jornada " + estado.IdJornada + ". Intente de nuevo." + Detalle(Libreria.MensajeError(error)),
                    TituloMensajes, MessageBoxButtons.OK, MessageBoxIcon.Error);
            txt_Ruta.Focus();   // listo para corregir o volver a intentar con Enter
        }

        // Limite de tiempo de las consultas a la central y a la sucursal: la consulta sigue en el servidor (es de
        // solo lectura), pero la carga se da por fallida y lo que regrese despues ya no se muestra
        private void tmr_Carga_Tick(object sender, EventArgs e)
        {
            EstadoCarga estado = cargaEnCurso;
            if (estado == null)
            {
                tmr_Carga.Stop();
                return;
            }

            string vencida = estado.Vencida();
            if (vencida == null)
                return;

            numeroCarga++;
            DetenerCarga();
            MessageBox.Show("La consulta tardó demasiado en responder. Intente de nuevo en unos minutos." + Detalle(vencida),
                TituloMensajes, MessageBoxButtons.OK, MessageBoxIcon.Error);
            txt_Ruta.Focus();
        }

        void DetenerCarga()
        {
            tmr_Carga.Stop();
            cargaEnCurso = null;
            lbl_Cargando.Visible = false;
            pb_Cargando.Visible = false;
            HabilitarCaptura(true);
            // Con UseWaitCursor = false Windows deja el cursor de espera hasta que se mueve el mouse; asignar el
            // cursor de la pantalla lo cambia en ese momento (igual que en Verificar Documento)
            UseWaitCursor = false;
            Cursor = Cursors.Default;
        }

        void HabilitarCaptura(bool habilitar)
        {
            txt_Ruta.Enabled = habilitar;
            txt_Jornada.Enabled = habilitar;
            button1.Enabled = habilitar;
            button3.Enabled = habilitar;
        }

        // Quita la ruta anterior de la pantalla, sin tocar IdRuta ni IdJornada
        void LimpiarResultados()
        {
            txt_peso.Text = "";
            txt_fecha.Text = "";
            txt_estado.Text = "";
            dgv_Direcciones.DataSource = null;
            dgv_Direcciones.Columns.Clear();
            dataGridView1.DataSource = null;
            dataGridView1.Columns.Clear();
        }

        private void txt_Jornada_TextChanged(object sender, EventArgs e)
        {
            QuitarEspaciosOrillas(txt_Jornada);
        }

        private void panel1_Paint(object sender, PaintEventArgs e)
        {

        }

        private void lbl_jornada_Click(object sender, EventArgs e)
        {

        }

        private void txt_estado_TextChanged(object sender, EventArgs e)
        {

        }

        // Sucursal (cod_estab) del deposito de Unigis; null si el deposito no tiene una configurada
        public string obtener_estab(string deposito)
        {
            string sql = "select rtrim(Cod_estab) from eyp_servidores where unigis='" + deposito + "'";
            DataTable de = Q.Consultar(sql);
            return de.Rows.Count == 0 ? null : de.Rows[0].ItemArray[0].ToString();
        }
        public bool EstabUser(string U, string deposito)
        {
            DataTable du;
            DataTable dtX = new DataTable();
            DataColumn dc = new DataColumn();
            dc.ColumnName = "Nombre";
            dtX.Columns.Add(dc);
            DataColumn dc2 = new DataColumn();
            dc2.ColumnName = "cod_estab";
            dtX.Columns.Add(dc2);
            du = Q.Consultar("select isnull(es.Unigis,'') from establecimientos_usuario eu " +
                             "left join usuarios u on eu.usuario = u.usuario " +
                             "left join Eyp_Servidores es on es.Cod_estab=eu.cod_estab "+
                             " Where u.usuario = '" + U + "' and(u.multi_establecimiento = 1 or u.cod_estab = eu.cod_estab) and acceso = '1' and acceso='1'");
                bool f = false;
                foreach (DataRow row2 in du.Rows)
                {
                    if (row2.ItemArray[0].ToString()==deposito)
                    {
                        f = true;
                    }
                }
            return f;
        }

        private void button2_Click_1(object sender, EventArgs e)
        {
            foreach (DataGridViewRow item in dataGridView1.Rows)
            {

                
                   // double pu = orc.d.Ordenes[x].Items[y].Peso / orc.d.Ordenes[x].Items[y].Bulto;
                    // MessageBox.Show(Convert.ToDouble(item.Cells[2].Value.ToString()).ToString());
                // orc.d.Ordenes[x].Items[y].Bulto = Convert.ToInt32(item.Cells[2].Value.ToString());
                MessageBox.Show(Convert.ToDouble(item.Cells[2].Value.ToString()).ToString()+"Cantidad"); 
 
            }
        }

        private void button3_Click(object sender, EventArgs e)
        {
            CrystalDecisions.CrystalReports.Engine.ReportDocument rp = new CrystalDecisions.CrystalReports.Engine.ReportDocument();
            //MessageBox.Show(Directory.GetCurrentDirectory() + "/R1534.rpt") ;
            rp.Load(Directory.GetCurrentDirectory() + "/R1534-Unigis.rpt");
            StringBuilder qry = new StringBuilder();
            DataColumn column = new DataColumn();


            if (ContainColumn("Producto", DAux))
            { DAux.Columns["Producto"].ColumnName = "Cod_Prod"; }
            if (ContainColumn("Documento", DAux)) { DAux.Columns["Documento"].ColumnName = "Folio"; }
            if (ContainColumn("Jornada", DAux)) { DAux.Columns["Jornada"].ColumnName = "notas"; }
            if (ContainColumn("ruta", DAux)) { DAux.Columns["ruta"].ColumnName = "notasEmbarque"; }
            rp.SetDataSource(DAux);
            Impresion imp = new Impresion(rp);
            imp.Show();

        }

        private void dataGridView1_CellMouseClick_1(object sender, DataGridViewCellMouseEventArgs e)
        {

        }

        private void Form2_FormClosing(object sender, FormClosingEventArgs e)
        {
            Microsoft.VisualBasic.Interaction.SaveSetting("Unigis-EYP", "Formularios", "TOPF2", this.Top.ToString());
            Microsoft.VisualBasic.Interaction.SaveSetting("Unigis-EYP", "Formularios", "LeftF2", this.Left.ToString());
            Microsoft.VisualBasic.Interaction.SaveSetting("Unigis-EYP", "Formularios", "WidthF2", this.Width.ToString());
            Microsoft.VisualBasic.Interaction.SaveSetting("Unigis-EYP", "Formularios", "HeightF2", this.Height.ToString());

          //  MessageBox.Show(Microsoft.VisualBasic.Interaction.GetSetting("Unigis-EYP", "Formularios", "TOPF6").ToString());

        }

        private void Actualizar_inicial (ObtenerRutaCompleta_Response.Ordenes orc1)
        {
            xmlwriterOrden xmlw = new xmlwriterOrden();
            string Estado = xmlw.stringtoxmlMOrden_INICIAL(orc1)[0].ToString();

        }

        private void button4_Click(object sender, EventArgs e)
        {

        }
    }

}




 
